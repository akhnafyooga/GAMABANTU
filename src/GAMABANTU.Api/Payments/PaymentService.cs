using GAMABANTU.Api.Data;
using GAMABANTU.Api.Flow;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Payments;

/// <summary>
/// Payments and refunds at Midtrans. Only Midtrans' own answer to our question moves a task:
/// not the browser, and not a message by itself.
/// </summary>
public sealed class PaymentService(AppDbContext db, FlowService flow, MidtransClient midtrans, IConfiguration config, ILogger<PaymentService> log)
{
    private static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(5), LookAgain = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan[] RefundWaits = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2)];
    private const int RefusalsBeforeByHand = 3, AtOnce = 20;

    /// <summary>How long a task waits for an answer about a payment whose time ran out.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromHours(1);

    public bool Enabled => midtrans.Enabled;

    /// <summary>Pretend payments, until there is a Midtrans key. The person confirms it themselves and no money moves.</summary>
    public bool Mock => !Enabled && config.GetValue<bool>("Payments:Mock");

    /// <summary>Null when the payment is recorded, or a sentence that says why not. Safe to call twice.</summary>
    public async Task<string?> ConfirmMockAsync(string id, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            db.ChangeTracker.Clear();
            if (await db.Checkouts.FirstOrDefaultAsync(c => c.Id == id, ct) is not { ByMidtrans: false } s || await flow.FindAsync(s.TaskId, ct) is not { } t) return "We can’t find this payment.";
            if (s.Status == CheckoutStatus.Paid) return null;
            if (s.Status != CheckoutStatus.Pending || s.ExpiresAt <= DateTime.UtcNow) return "This code doesn’t work any more. Get a new one on the task.";
            await flow.PaymentArrivedAsync(t, s, ct);
            if (await flow.SaveAsync(ct)) return null;
        }
        return FlowService.JustChanged;
    }

    public Task StartAsync(CheckoutSession session, CancellationToken ct)
    {
        session.ByMidtrans = true;
        return midtrans.StartAsync(session, ct);
    }

    /// <summary>Asks Midtrans about one payment and does what follows. Not more often than every few seconds, unless it has to.</summary>
    public async Task CheckAsync(string id, bool now, CancellationToken ct)
    {
        if (await db.Checkouts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct) is not { ByMidtrans: true } s || s.Status == CheckoutStatus.Paid) return;
        var (time, limit) = (DateTime.UtcNow, DateTime.UtcNow - AskAgain);
        var mine = await db.Checkouts.Where(c => c.Id == id && (c.CheckedAt == null || c.CheckedAt <= limit)).ExecuteUpdateAsync(x => x.SetProperty(c => c.CheckedAt, time), ct) == 1;
        if (!mine && !now) return;
        await ApplyAsync(id, await midtrans.AskAsync(id, ct), ct);
    }

    /// <summary>
    /// Stops the payment that is running for this task. False when the money was already there: then the task has moved on.
    /// </summary>
    public async Task<bool> StopAsync(int taskId, CancellationToken ct)
    {
        foreach (var id in await db.Checkouts.Where(c => c.TaskId == taskId && c.ByMidtrans && c.Status == CheckoutStatus.Pending).Select(c => c.Id).ToListAsync(ct))
        {
            await midtrans.ExpireAsync(id, ct);
            var answer = await midtrans.AskAsync(id, ct);
            await ApplyAsync(id, answer, ct, stopped: answer.Unknown);
            if (answer.Paid) return false;
            if (!answer.Over && !answer.Unknown) throw new PaymentsDownException($"Midtrans didn't stop {id}: {answer.Status}");
        }
        return true;
    }

    /// <summary>For a code the person never saw. If this fails it runs out by itself.</summary>
    public async Task ForgetAsync(CheckoutSession s)
    {
        try
        {
            await midtrans.ExpireAsync(s.Id, CancellationToken.None);
        }
        catch (PaymentsDownException e)
        {
            log.LogWarning(e, "Payment {Id} runs out by itself.", s.Id);
        }
    }

    /// <summary>Everything that waits: payments without news and refunds to send. Any visit starts this.</summary>
    public async Task RunDueAsync(CancellationToken ct)
    {
        // Nobody has to send back pretend money. Bank transfers still go through support.
        foreach (var r in await db.Refunds.Where(r => !r.ByHand && r.State == RefundState.OnItsWay && db.Checkouts.Any(c => c.Id == r.CheckoutId && !c.ByMidtrans)).Take(AtOnce).ToListAsync(ct))
            await flow.RefundSentAsync(r, ct);
        await flow.SaveAsync(ct);
        db.ChangeTracker.Clear();

        if (!Enabled) return;
        var now = DateTime.UtcNow;
        var look = now - LookAgain;
        var quiet = await db.Checkouts.Where(c => c.ByMidtrans && c.Status == CheckoutStatus.Pending && (c.CheckedAt == null || c.CheckedAt <= look)).OrderBy(c => c.ExpiresAt).Select(c => c.Id).Take(AtOnce).ToListAsync(ct);
        foreach (var id in quiet) await TryAsync(id, () => CheckAsync(id, now: false, ct));

        var refunds = await db.Refunds
            .Where(r => !r.ByHand && r.State == RefundState.OnItsWay && (r.NextTry == null || r.NextTry <= now) && db.Checkouts.Any(c => c.Id == r.CheckoutId && c.ByMidtrans))
            .OrderBy(r => r.At).Select(r => r.Id).Take(AtOnce).ToListAsync(ct);
        foreach (var id in refunds) await TryAsync($"refund {id}", () => RefundAsync(id, ct));
    }

    private async Task TryAsync(string what, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (PaymentsDownException e)
        {
            log.LogWarning(e, "We ask Midtrans about {What} again later.", what);
        }
        db.ChangeTracker.Clear();
    }

    private async Task ApplyAsync(string id, MidtransAnswer answer, CancellationToken ct, bool stopped = false)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            db.ChangeTracker.Clear();
            if (await db.Checkouts.FirstOrDefaultAsync(c => c.Id == id, ct) is not { } s || s.Status == CheckoutStatus.Paid || await flow.FindAsync(s.TaskId, ct) is not { } t) return;
            if (answer.Paid)
            {
                if (!answer.Matches(s))
                {
                    log.LogError("Midtrans says {Id} is paid, but for another amount or order: {Order} {Amount}.", id, answer.OrderId, answer.GrossAmount);
                    return;
                }
                await flow.PaymentArrivedAsync(t, s, ct);
            }
            else if (s.Status == CheckoutStatus.Pending && (stopped || answer.Over || s.ExpiresAt + Patience < DateTime.UtcNow || answer.Unknown && s.ExpiresAt < DateTime.UtcNow))
            {
                s.Status = CheckoutStatus.Expired;
                if (t.CheckoutUntil == s.ExpiresAt) t.CheckoutUntil = null;
            }
            else return;
            if (await flow.SaveAsync(ct)) return; // Otherwise someone changed the task at the same moment. Look at it again.
        }
        throw new PaymentsDownException($"Couldn't save the news about {id}.");
    }

    private async Task RefundAsync(int id, CancellationToken ct)
    {
        if (await db.Refunds.FirstOrDefaultAsync(r => r.Id == id, ct) is not { CheckoutId: { } order, ByHand: false, State: RefundState.OnItsWay } r) return;
        r.NextTry = DateTime.UtcNow + RefundWaits[Math.Min(r.Tries, RefundWaits.Length - 1)];
        r.Tries++;
        if (!await flow.SaveAsync(ct)) return; // Another visit is sending it.

        // "Refused" can also mean that an earlier try worked and we never heard back, so look before deciding.
        var answer = await midtrans.RefundAsync(order, r.Amount, ct);
        var sent = answer.StatusCode == "200" || (await midtrans.AskAsync(order, ct)).Refunded;
        if (!sent)
        {
            r.Refusals++;
            log.LogWarning("Midtrans refused refund {Id}: {Code} {Message}", id, answer.StatusCode, answer.Message);
        }
        if (sent) await flow.RefundSentAsync(r, ct);
        else if (r.Refusals >= RefusalsBeforeByHand) await flow.RefundByHandAsync(r, ct);
        await flow.SaveAsync(ct);
    }
}

/// <summary>Does the payment work that waits, away from the visit that started it, so a slow Midtrans never slows down a page.</summary>
public sealed class PaymentWorker(IServiceScopeFactory scopes, ILogger<PaymentWorker> log) : BackgroundService
{
    private readonly SemaphoreSlim wake = new(0, 1);

    public void Wake()
    {
        try
        {
            wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // It is already going to look.
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (true)
        {
            await wake.WaitAsync(ct);
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PaymentService>().RunDueAsync(ct);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                log.LogError(e, "Payment work failed. The next visit tries again.");
            }
        }
    }
}
