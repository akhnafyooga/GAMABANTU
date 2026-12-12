using System.Security.Claims;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Flow;
using GAMABANTU.Api.Payments;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Endpoints;

/// <summary>One call with everything the website shows to one person. It asks again every 15 seconds.</summary>
public static class UpdateEndpoints
{
    private const int OpenTasks = 100, NoticesShown = 50;

    public static IEndpointRouteBuilder MapUpdates(this IEndpointRouteBuilder app, bool testTools)
    {
        // "task" and "person" add one the page needs that isn't in the lists.
        app.MapGet("/api/updates", async (int? task, string? person, ClaimsPrincipal principal, AppDbContext db, FlowService flow, SupportTeam support, PaymentWorker worker, PaymentService payments, IConfiguration config, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            await flow.RunDueAsync(ct);
            worker.Wake();
            db.ChangeTracker.Clear();
            var userId = principal.UserId();
            var user = userId is null ? null : await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
            var me = user?.Id;

            var tasks = await db.OpenTasksFor(me).AsNoTracking().Where(t => t.RequesterId != me).OrderByDescending(t => t.CreatedAt).Take(OpenTasks).ToListAsync(ct);
            if (me is not null) tasks.AddRange(await db.Tasks.AsNoTracking().Where(t => t.RequesterId == me || t.TaskerId == me).OrderBy(t => t.Id).ToListAsync(ct));
            if (task is not null && tasks.All(t => t.Id != task) && await db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == task, ct) is { } extra && extra.CanSee(me)
                && (extra.IsParticipant(me) || !await db.AreBlockedAsync(me, extra.RequesterId, ct))) tasks.Add(extra);
            var visible = tasks.Select(t => t.ToDto(me)).ToList();
            if (user is null) return Results.Ok(new AppState(null, visible, [], [], [], [], [], [], [], null, testTools, GoogleClientId: config["Auth:Google:ClientId"] is { Length: > 0 } google ? google : null, MockPayments: payments.Mock, TestMode: flow.TestMode));

            var blocked = await db.Blocks.Where(b => b.ById == me).OrderBy(b => b.At).Select(b => b.PersonId).ToListAsync(ct);
            var shown = visible.SelectMany(t => new[] { t.RequesterId, t.TaskerId }).Concat(blocked).Append(me).Append(person).OfType<string>().Distinct().ToList();
            var reviews = await db.Reviews.AsNoTracking().Where(r => shown.Contains(r.ToId) || r.FromId == me).OrderByDescending(r => r.At).ThenBy(r => r.Id).ToListAsync(ct);
            var known = shown.Concat(reviews.Select(r => r.FromId)).Distinct().ToList(); // Reviews show who wrote them.
            var done = await db.Tasks.Where(t => t.Status == JobStatus.Completed && known.Contains(t.TaskerId!)).GroupBy(t => t.TaskerId!).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
            var people = await db.Users.AsNoTracking().Where(u => known.Contains(u.Id)).OrderBy(u => u.Id).ToListAsync(ct);
            var mine = visible.Where(t => t.RequesterId == me).ToList();
            var unpaid = mine.Where(t => t.Status is JobStatus.AwaitingPayment or JobStatus.InProgress).Select(t => t.Id).ToList();

            // Only the chat with the current Tasker of each task.
            var chats = await db.Messages
                .Where(m => db.Tasks.Any(t => t.Id == m.TaskId && t.TaskerId == m.TaskerId && (t.RequesterId == me || t.TaskerId == me)))
                .GroupBy(m => m.TaskId).Select(g => new { g.Key, Count = g.Count(), Unread = g.Count(m => m.SenderId != me && !m.Read) })
                .OrderBy(c => c.Key).ToListAsync(ct);

            return Results.Ok(new AppState(
                user.ToAccount(), visible,
                [.. people.Select(u => u.ToPerson(done.GetValueOrDefault(u.Id)))],
                [.. reviews.Select(r => r.ToDto())],
                [.. await db.Notices.AsNoTracking().Where(n => n.UserId == me).OrderByDescending(n => n.At).ThenByDescending(n => n.Id).Take(NoticesShown).ToListAsync(ct)],
                [.. await db.Payouts.AsNoTracking().Where(p => p.UserId == me).OrderByDescending(p => p.At).ToListAsync(ct)],
                [.. await db.Refunds.AsNoTracking().Where(r => r.UserId == me).OrderByDescending(r => r.At).ToListAsync(ct)],
                await db.Checkouts.AsNoTracking().Where(c => unpaid.Contains(c.TaskId)).OrderBy(c => c.ExpiresAt).ToListAsync(ct),
                [.. chats.Select(c => new ChatSummary(c.Key, c.Count, c.Unread))],
                mine.Where(t => t.Place is not null).MaxBy(t => t.CreatedAt)?.Place, testTools,
                support.Has(user) ? await SupportEndpoints.CountAsync(db, user.Id, ct) : null, Blocked: blocked, MockPayments: payments.Mock, TestMode: flow.TestMode,
                DemoOther: flow.TestMode && DemoAccounts.OtherOf(me) is { } other ? await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == other && u.DeletedAt == null, ct) is { } otherPerson ? FlowService.First(otherPerson) : null : null));
        });

        var notices = app.MapGroup("/api/me/notices").RequireAuthorization();

        notices.MapPost("/{id:int}/read", async (int id, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            var me = principal.UserId();
            await db.Notices.Where(n => n.Id == id && n.UserId == me).ExecuteUpdateAsync(s => s.SetProperty(n => n.Read, true), ct);
            return Results.NoContent();
        });

        notices.MapPost("/read", async (ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            var me = principal.UserId();
            await db.Notices.Where(n => n.UserId == me && !n.Read).ExecuteUpdateAsync(s => s.SetProperty(n => n.Read, true), ct);
            return Results.NoContent();
        });

        return app;
    }
}
