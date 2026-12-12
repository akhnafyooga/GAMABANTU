using System.Security.Claims;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Flow;
using GAMABANTU.Api.Payments;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Endpoints;

/// <summary>Paying for a task. With a Midtrans key it runs in their sandbox, otherwise it is a mock payment.</summary>
public static class PaymentEndpoints
{
    public const string JustPaid = "Your payment just came in. Look at the task again.";

    public static IEndpointRouteBuilder MapPayments(this IEndpointRouteBuilder app)
    {
        var checkout = app.MapGroup("/api/tasks/{id:int}/checkout").RequireAuthorization();

        checkout.MapPost("", async (int id, CheckoutRequest body, ClaimsPrincipal principal, AppDbContext db, FlowService flow, PaymentService payments, CancellationToken ct) =>
        {
            var me = principal.UserId()!;
            if (!payments.Enabled && !payments.Mock) return Replies.Conflict("Payments aren’t open yet.");
            if (!Enum.IsDefined(body.Method)) return Replies.Invalid("Choose how you want to pay.");
            await flow.RunDueAsync(ct);
            if (await flow.FindAsync(id, ct) is not { } t || !t.IsParticipant(me)) return Replies.NotFound();
            var now = DateTime.UtcNow;
            if (!TaskFlow.CanStartCheckout(t, me, now)) return Replies.Conflict("This task can’t be paid any more. Look at it again.");
            if (await db.Checkouts.FirstOrDefaultAsync(c => c.TaskId == id && c.TaskerId == t.TaskerId && c.Status == CheckoutStatus.Pending && c.ExpiresAt > now, ct) is { } open) return Results.Ok(open);

            var transfer = body.Method == PayMethod.VirtualAccount;
            var session = new CheckoutSession
            {
                Id = $"GB-{id}-{Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()}", TaskId = id, TaskerId = t.TaskerId, Method = body.Method,
                Bank = !transfer ? null : Catalog.Banks.Contains(body.Bank ?? "") ? body.Bank : "BCA",
                VaNumber = transfer ? $"0000 0000 {id:0000} {t.Price / 1000 % 10000:0000}" : null,
                Amount = t.Price, ExpiresAt = now + Catalog.CheckoutWindow, Status = CheckoutStatus.Pending,
            };
            if (payments.Enabled) await payments.StartAsync(session, ct);
            db.Checkouts.Add(session);
            t.CheckoutUntil = session.ExpiresAt;
            if (await flow.SaveAsync(ct)) return Results.Ok(session);
            if (session.ByMidtrans) await payments.ForgetAsync(session);
            return Replies.Conflict(FlowService.JustChanged);
        });

        // "Paid yet?" The payment window asks every few seconds.
        checkout.MapGet("/{payment}", async (int id, string payment, ClaimsPrincipal principal, AppDbContext db, PaymentService payments, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            var me = principal.UserId();
            if (!await db.Checkouts.AnyAsync(c => c.Id == payment && c.TaskId == id && db.Tasks.Any(t => t.Id == id && t.RequesterId == me), ct)) return Replies.NotFound("We can’t find this payment.");
            await payments.CheckAsync(payment, now: false, ct);
            return Results.Ok(await db.Checkouts.AsNoTracking().FirstAsync(c => c.Id == payment, ct));
        });

        checkout.MapPost("/stop", async (int id, ClaimsPrincipal principal, AppDbContext db, FlowService flow, PaymentService payments, CancellationToken ct) =>
        {
            var me = principal.UserId();
            if (!await db.Tasks.AnyAsync(t => t.Id == id && t.RequesterId == me, ct)) return Replies.NotFound();
            if (!await payments.StopAsync(id, ct)) return Replies.Conflict(JustPaid);
            var t = (await flow.FindAsync(id, ct))!;
            foreach (var c in await db.Checkouts.Where(c => c.TaskId == id && !c.ByMidtrans && c.Status == CheckoutStatus.Pending).ToListAsync(ct)) c.Status = CheckoutStatus.Expired;
            t.CheckoutUntil = null;
            return await flow.SaveAsync(ct) ? Results.NoContent() : Replies.Conflict(FlowService.JustChanged);
        });

        // The code on the screen opens /pay/{id} on any phone. Like a real QR code, whoever has it can pay. Opening it doesn't pay yet.
        app.MapGet("/api/pay/{payment}", async (string payment, AppDbContext db, PaymentService payments, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            if (!payments.Mock || await db.Checkouts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == payment && !c.ByMidtrans, ct) is not { } s) return Replies.NotFound("We can’t find this payment.");
            var title = await db.Tasks.Where(t => t.Id == s.TaskId).Select(t => t.Title).FirstAsync(ct);
            var over = s.Status == CheckoutStatus.Pending && s.ExpiresAt <= DateTime.UtcNow;
            return Results.Ok(new MockPayment(s.Id, title, s.Amount, s.ExpiresAt, over ? CheckoutStatus.Expired : s.Status));
        });

        app.MapPost("/api/pay/{payment}", async (string payment, PaymentService payments, CancellationToken ct) =>
            !payments.Mock ? Replies.NotFound("We can’t find this payment.")
            : await payments.ConfirmMockAsync(payment, ct) is { } problem ? Replies.Conflict(problem) : Results.NoContent());

        // Midtrans calls this when something happens to a payment. The message only makes us ask them ourselves.
        app.MapPost("/api/payments/webhook", async (MidtransAnswer message, MidtransClient midtrans, PaymentService payments, CancellationToken ct) =>
        {
            if (!midtrans.IsSigned(message)) return Replies.Forbidden("This message isn’t from Midtrans.");
            await payments.CheckAsync(message.OrderId!, now: true, ct); // When this fails they get a 503 and try again later.
            return Results.Ok();
        });

        return app;
    }
}
