using System.Security.Claims;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Flow;
using GAMABANTU.Api.Storage;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Endpoints;

/// <summary>Plays the payment company, support and the clock on my own tasks. Mapped for local runs and tests only.</summary>
public static class TestToolEndpoints
{
    public static IEndpointRouteBuilder MapTestTools(this IEndpointRouteBuilder app)
    {
        var dev = app.MapGroup("/api/dev").RequireAuthorization();

        dev.MapPost("/checkouts/{id}/paid", async (string id, ClaimsPrincipal principal, AppDbContext db, FlowService flow, CancellationToken ct) =>
        {
            if (await db.Checkouts.FirstOrDefaultAsync(c => c.Id == id, ct) is not { } session) return Replies.NotFound();
            if (await flow.FindAsync(session.TaskId, ct) is not { } t || t.RequesterId != principal.UserId()) return Replies.NotFound();
            await flow.PaymentArrivedAsync(t, session, ct);
            return await flow.SaveAsync(ct) ? Results.NoContent() : Replies.Conflict(FlowService.JustChanged);
        });

        // A support decision such as "SupportRefund", or "clock", "late" or "refunded".
        dev.MapPost("/tasks/{id:int}/{move}", async (int id, string move, ClaimsPrincipal principal, AppDbContext db, FlowService flow, CancellationToken ct) =>
        {
            if (await flow.FindAsync(id, ct) is not { } t || !t.IsParticipant(principal.UserId())) return Replies.NotFound();
            string? problem = null;
            switch (move)
            {
                case "late":
                    t.NeededBy = TaskFlow.Today(DateTime.UtcNow).AddDays(-1);
                    break;
                case "refunded":
                    foreach (var r in await db.Refunds.Where(r => r.TaskId == id).ToListAsync(ct)) r.State = RefundState.Sent;
                    if (t.Refund is not null) t.Refund = RefundState.Sent;
                    break;
                case "clock":
                    problem = TaskFlow.NextClock(t) is { } clock ? await flow.MoveAsync(t, clock.Action, TaskFlow.Clock, null, t.Tasker, ct) : FlowService.JustChanged;
                    break;
                default:
                    problem = Enum.TryParse<FlowAction>(move, out var action) ? await flow.MoveAsync(t, action, TaskFlow.Support, null, t.Tasker, ct) : FlowService.JustChanged;
                    break;
            }
            if (problem is not null) return Replies.Conflict(problem);
            return await flow.SaveAsync(ct) ? Results.NoContent() : Replies.Conflict(FlowService.JustChanged);
        });

        dev.MapPost("/card", async (CardDecision body, ClaimsPrincipal principal, AppDbContext db, FlowService flow, IPhotoStore store, CancellationToken ct) =>
        {
            if (await db.Users.FindAsync([principal.UserId()], ct) is not { CardState: CardState.Waiting } user) return Replies.Conflict("No card is waiting.");
            if (body.Ok && user.CardNim.Length > 0 && await db.Users.AnyAsync(u => u.Nim == user.CardNim && u.Id != user.Id, ct)) return Replies.Conflict("Another account already uses this NIM.");
            if (user.CardPhoto is { } photo) store.Delete(AccountEndpoints.Cards, photo);
            if (body.Ok)
            {
                AccountEndpoints.Accept(user);
                flow.Notify(user.Id, "Your student card is checked. You can post and claim now.", "account", NoticeKind.Info);
            }
            else
            {
                (user.CardState, user.CardPhoto, user.CardReason) = (CardState.Refused, null, "The photo is too blurry to read.");
                flow.Notify(user.Id, "We couldn’t check your student card. See why and try again.", "student-card", NoticeKind.Info);
            }
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        return app;
    }
}
