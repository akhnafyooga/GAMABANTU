using System.Security.Claims;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Flow;
using GAMABANTU.Api.Storage;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Endpoints;

/// <summary>Plays the payment company, support and the clock on my own tasks. For local runs, tests, and the demo people of test mode.</summary>
public static class TestToolEndpoints
{
    public static IEndpointRouteBuilder MapTestTools(this IEndpointRouteBuilder app, bool testTools)
    {
        var dev = app.MapGroup("/api/dev").RequireAuthorization();

        if (testTools) dev.MapPost("/checkouts/{id}/paid", async (string id, ClaimsPrincipal principal, AppDbContext db, FlowService flow, CancellationToken ct) =>
        {
            if (await db.Checkouts.FirstOrDefaultAsync(c => c.Id == id, ct) is not { } session) return Replies.NotFound();
            if (session.ByMidtrans) return Replies.Conflict("Pay this one in the Midtrans simulator.");
            if (await flow.FindAsync(session.TaskId, ct) is not { } t || t.RequesterId != principal.UserId()) return Replies.NotFound();
            await flow.PaymentArrivedAsync(t, session, ct);
            return await flow.SaveAsync(ct) ? Results.NoContent() : Replies.Conflict(FlowService.JustChanged);
        });

        // A support decision such as "SupportRefund", or "clock", "late" or "refunded".
        dev.MapPost("/tasks/{id:int}/{move}", async (int id, string move, ClaimsPrincipal principal, AppDbContext db, FlowService flow, CancellationToken ct) =>
        {
            if (!testTools && !(flow.TestMode && DemoAccounts.Is(principal.UserId()))) return Replies.NotFound();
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

        if (testTools) dev.MapPost("/card", async (CardDecision body, ClaimsPrincipal principal, AppDbContext db, FlowService flow, IPhotoStore store, CancellationToken ct) =>
        {
            if (await db.Users.FindAsync([principal.UserId()], ct) is not { } user) return Results.Unauthorized();
            if (await AccountEndpoints.DecideCardAsync(user, body.Ok, SupportRules.CardReasons[0], db, flow, store, ct) is { } problem) return Replies.Conflict(problem);
            return Results.NoContent();
        });

        return app;
    }
}
