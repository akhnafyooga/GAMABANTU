using GAMABANTU.Api.Data;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Flow;

/// <summary>Moves tasks with <see cref="TaskFlow"/> and does what follows: money, refunds and notifications, all in one save.</summary>
public sealed class FlowService(AppDbContext db)
{
    public const string JustChanged = "This task just changed. Look at it again.";

    /// <summary>Runs every clock and reminder that is due. Any visit does this for everyone, so nothing waits for one person to come back.</summary>
    public async Task RunDueAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var due = await db.Tasks.Where(t => t.DueAt <= now).OrderBy(t => t.DueAt).Select(t => t.Id).Take(50).ToListAsync(ct);
        foreach (var id in due)
        {
            if (await FindAsync(id, ct) is not { } t) continue;
            var tasker = t.Tasker;
            if (TaskFlow.RunClock(t, now) is { } action) await AfterAsync(t, action, TaskFlow.Clock, tasker, ct);
            else if (TaskFlow.ReminderDue(t, now))
            {
                t.RemindedAt = now;
                if (FlowNotices.Reminder(t, First(tasker)) is { } n) Notify(t.RequesterId, n.Text, $"tasks/{id}", n.Kind);
            }
            if (!await SaveAsync(ct)) db.ChangeTracker.Clear(); // Someone else's visit did it first.
        }
    }

    public Task<TaskEntity?> FindAsync(int id, CancellationToken ct) =>
        db.Tasks.Include(t => t.Requester).Include(t => t.Tasker).FirstOrDefaultAsync(t => t.Id == id, ct);

    /// <summary>Does one step. Returns null when it worked, or the reason. Nothing is saved yet.</summary>
    public async Task<string?> MoveAsync(TaskEntity t, FlowAction action, string by, FlowInput? input, UserEntity? tasker, CancellationToken ct)
    {
        if (TaskFlow.Do(t, action, by, DateTime.UtcNow, input) is { } problem) return problem;
        if (action is FlowAction.Report or FlowAction.Answer && input is not null)
        {
            db.Reports.Add(new ReportEntity
            {
                TaskId = t.Id, ReporterId = by, Reason = action == FlowAction.Answer ? "Answer" : input.Reason,
                Details = input.Text.Trim(), Photos = input.PhotoList, At = DateTime.UtcNow,
            });
        }
        await AfterAsync(t, action, by, tasker, ct);
        return null;
    }

    /// <summary>The payment company says money arrived. Safe to call twice.</summary>
    public async Task PaymentArrivedAsync(TaskEntity t, CheckoutSession session, CancellationToken ct)
    {
        switch (TaskFlow.PaymentArrived(t, session, DateTime.UtcNow))
        {
            case PaymentResult.Started:
                await AfterAsync(t, FlowAction.Pay, t.RequesterId, t.Tasker, ct);
                Notify(t.RequesterId, $"Payment verified for “{t.Title}”. {First(t.Tasker)} can start.", $"tasks/{t.Id}", NoticeKind.Payment);
                break;
            case PaymentResult.SentBack:
                await AddRefundAsync(t, session.Amount, TaskFlow.FirstRefundState(session.Method), ct);
                Notify(t.RequesterId, $"Your payment for “{t.Title}” came in too late. {Fmt.Rp(session.Amount)} goes back to you.", $"tasks/{t.Id}", NoticeKind.Payment);
                break;
        }
    }

    /// <summary>Refunds that waited for a bank account can go out now.</summary>
    public async Task SendRefundsAsync(string userId, CancellationToken ct)
    {
        foreach (var r in await db.Refunds.Where(r => r.UserId == userId && r.State == RefundState.NeedsAccount).ToListAsync(ct))
        {
            r.State = RefundState.OnItsWay;
            if (await db.Tasks.FirstOrDefaultAsync(t => t.Id == r.TaskId, ct) is { Refund: not null } t) t.Refund = r.State;
        }
    }

    public void Notify(string userId, string text, string href, NoticeKind kind) =>
        db.Notices.Add(new NoticeEntity { UserId = userId, Text = text, Href = href, Kind = kind, At = DateTime.UtcNow });

    /// <summary>False when another request changed the task first. Then nothing of this one is saved.</summary>
    public async Task<bool> SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.Entries.Any(e => e.Entity is PayoutEntity))
        {
            return false; // A second payout for one task also means that someone was first.
        }
    }

    /// <param name="tasker">The Tasker before the step, because giving a job back clears it.</param>
    private async Task AfterAsync(TaskEntity t, FlowAction action, string by, UserEntity? tasker, CancellationToken ct)
    {
        if (t.Status == JobStatus.Completed && action != FlowAction.Report)
            db.Payouts.Add(new PayoutEntity { UserId = t.TaskerId!, TaskId = t.Id, Title = t.Title, Amount = t.Price, At = DateTime.UtcNow });
        if (t.Status == JobStatus.Cancelled && t.Money == Money.Refunded) await AddRefundAsync(t, t.Price, t.Refund!.Value, ct);

        if (by != t.RequesterId && FlowNotices.For(action, t, toRequester: true, First(tasker)) is { } r)
            Notify(t.RequesterId, r.Text, $"tasks/{t.Id}", r.Kind);
        if (tasker is not null && by != tasker.Id && FlowNotices.For(action, t, toRequester: false, First(t.Requester)) is { } n)
            Notify(tasker.Id, n.Text, t.TaskerId != tasker.Id ? "find-jobs" : action == FlowAction.Confirm ? "earnings" : $"jobs/{t.Id}", n.Kind);
    }

    private async Task AddRefundAsync(TaskEntity t, int amount, RefundState state, CancellationToken ct)
    {
        var requester = t.Requester ?? await db.Users.FirstAsync(u => u.Id == t.RequesterId, ct);
        if (state == RefundState.NeedsAccount && requester.PayoutBank is not null) state = RefundState.OnItsWay;
        if (t.Refund is not null) t.Refund = state;
        db.Refunds.Add(new RefundEntity { UserId = t.RequesterId, TaskId = t.Id, Title = t.Title, Amount = amount, State = state, At = DateTime.UtcNow });
    }

    public static string First(UserEntity? u) => u?.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "The Tasker";
}
