using System.Security.Claims;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Flow;
using GAMABANTU.Api.Storage;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Endpoints;

/// <summary>For the people in <see cref="SupportTeam"/>. Everyone else gets "not found". Nobody decides about their own task, card or refund.</summary>
public static class SupportEndpoints
{
    private const string Receipts = "receipts";
    private const string Gone = "This isn’t waiting any more. Someone may have handled it already.";

    // ------------------------------------------------------------------ what is waiting

    /// <summary>On hold, or with a report that nobody looked at yet.</summary>
    private static IQueryable<TaskEntity> Cases(AppDbContext db) =>
        db.Tasks.Where(t => t.Status == JobStatus.OnHold || db.Reports.Any(r => r.TaskId == t.Id && r.HandledAt == null));
    private static IQueryable<UserEntity> Cards(AppDbContext db) => db.Users.Where(u => u.CardState == CardState.Waiting);
    private static IQueryable<RefundEntity> Refunds(AppDbContext db) => db.Refunds.Where(r => r.ByHand && r.State == RefundState.OnItsWay);

    /// <summary>Without the ones about me. A report I sent is about me too, even if I left the task since.</summary>
    private static IQueryable<TaskEntity> CasesFor(AppDbContext db, string me) =>
        Cases(db).Where(t => t.RequesterId != me && (t.TaskerId == null || t.TaskerId != me) && !db.Reports.Any(r => r.TaskId == t.Id && r.ReporterId == me));

    public static async Task<int> CountAsync(AppDbContext db, string me, CancellationToken ct) =>
        await CasesFor(db, me).CountAsync(ct) + await Cards(db).CountAsync(u => u.Id != me, ct) + await Refunds(db).CountAsync(r => r.UserId != me, ct);

    public static IEndpointRouteBuilder MapSupport(this IEndpointRouteBuilder app)
    {
        // The person who paid can see the receipt of their refund.
        app.MapGet("/api/refunds/{id:int}/receipt", async (int id, ClaimsPrincipal principal, AppDbContext db, IPhotoStore store, HttpResponse response, CancellationToken ct) =>
        {
            var me = principal.UserId();
            return await db.Refunds.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.UserId == me, ct) is { ReceiptFile: { } file }
                ? Photo(store, Receipts, file, response) : Replies.NotFound("We can’t find this photo.");
        }).RequireAuthorization();

        var support = app.MapGroup("/api/support").RequireAuthorization();
        support.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var team = http.RequestServices.GetRequiredService<SupportTeam>();
            return await team.HasAsync(http.RequestServices.GetRequiredService<AppDbContext>(), http.User.UserId(), http.RequestAborted)
                ? await next(context) : Replies.NotFound("This address doesn’t exist.");
        });

        support.MapGet("", async (ClaimsPrincipal principal, AppDbContext db, FlowService flow, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            await flow.RunDueAsync(ct);
            db.ChangeTracker.Clear();
            var (me, now) = (principal.UserId()!, DateTime.UtcNow);

            var cases = await ViewAsync(db, await CasesFor(db, me).AsNoTracking().ToListAsync(ct), now, ct);
            var waiting = await Cards(db).AsNoTracking().Where(u => u.Id != me).OrderBy(u => u.CardSentAt).ToListAsync(ct);
            var nims = waiting.Select(u => u.CardNim).Where(n => n.Length > 0).ToList();
            var used = await db.Users.AsNoTracking().Where(u => u.Nim != null && nims.Contains(u.Nim)).ToDictionaryAsync(u => u.Nim!, u => u.Email, ct);
            var back = await Refunds(db).AsNoTracking().Where(r => r.UserId != me).OrderBy(r => r.At).ToListAsync(ct);
            var payees = back.Select(r => r.UserId).Distinct().ToList();
            var accounts = await db.Users.AsNoTracking().Where(u => payees.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);
            var all = await Cases(db).CountAsync(ct) + await Cards(db).CountAsync(ct) + await Refunds(db).CountAsync(ct);

            return Results.Ok(new SupportInbox(
                [.. cases.OrderByDescending(c => c.Late).ThenByDescending(c => c.NeedsDecision).ThenBy(c => c.At)],
                [.. waiting.Select(u => new SupportCard(u.Id, u.Name, u.Email, u.CardKind, u.CardName, u.CardNim, u.CardReason, u.CardSentAt, u.CardSentAt + StudentCards.SupportTime < now, used.GetValueOrDefault(u.CardNim)))],
                [.. back.Select(r => (Refund: r, To: accounts[r.UserId])).Select(x => new SupportRefund(x.Refund.Id, x.Refund.TaskId, x.Refund.Title, x.Refund.Amount, x.Refund.At, x.To.PayoutBank ?? "", x.To.PayoutAccountNumber ?? "", x.To.PayoutAccountName ?? ""))],
                Math.Max(0, all - cases.Count - waiting.Count - back.Count)));
        });

        // ------------------------------------------------------------------ problems

        support.MapGet("/tasks/{id:int}", async (int id, ClaimsPrincipal principal, AppDbContext db, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            if (await CasesFor(db, principal.UserId()!).AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct) is not { } t) return Replies.NotFound(Gone);
            var view = (await ViewAsync(db, [t], DateTime.UtcNow, ct))[0];
            var messages = await Chat(db, t).AsNoTracking().OrderBy(m => m.Id).ToListAsync(ct);
            foreach (var m in messages.Where(m => m.Photo is not null)) m.Photo = Link(m.Photo!);
            return Results.Ok(view with { Messages = messages });
        });

        support.MapGet("/tasks/{id:int}/photos/{file}", async (int id, string file, ClaimsPrincipal principal, AppDbContext db, IPhotoStore store, HttpResponse response, CancellationToken ct) =>
        {
            var link = TaskPhotos.LinkTo(id, file);
            if (await CasesFor(db, principal.UserId()!).AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct) is not { } t) return Replies.NotFound(Gone);
            var reports = await db.Reports.AsNoTracking().Where(r => r.TaskId == id).ToListAsync(ct);
            List<List<string>> lists = [t.Photos, t.ProofPhotos, t.NobodyHerePhotos, t.FixPhotos, t.FixedPhotos, .. reports.Select(r => r.Photos)];
            return lists.Any(l => l.Contains(link)) || await Chat(db, t).AnyAsync(m => m.Photo == link, ct) ? Photo(store, id.ToString(), file, response) : Replies.NotFound("We can’t find this photo.");
        });

        support.MapPost("/tasks/{id:int}/decide", async (int id, SupportDecision body, ClaimsPrincipal principal, AppDbContext db, FlowService flow, CancellationToken ct) =>
        {
            if (!SupportRules.IsDecision(body.Action)) return Replies.Invalid("Choose what happens with the money.");
            if (SupportRules.NoteProblem(body.Note) is { } wrong) return Replies.Invalid(wrong);
            if (!await CasesFor(db, principal.UserId()!).AnyAsync(t => t.Id == id, ct) || await flow.FindAsync(id, ct) is not { } t) return Replies.NotFound(Gone);
            if (await flow.MoveAsync(t, body.Action, TaskFlow.Support, new FlowInput(Text: body.Note), t.Tasker, ct) is { } problem) return Replies.Conflict(problem);
            return await flow.SaveAsync(ct) ? Results.NoContent() : Replies.Conflict(FlowService.JustChanged);
        });

        // Reports from before the payment or after the end. There is no money to decide about.
        support.MapPost("/tasks/{id:int}/read", async (int id, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await CasesFor(db, principal.UserId()!).AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct) is not { } t) return Replies.NotFound(Gone);
            if (t.Status == JobStatus.OnHold) return Replies.Conflict("The money is held. Decide who gets it.");
            DateTime? now = DateTime.UtcNow;
            await db.Reports.Where(r => r.TaskId == id && r.HandledAt == null).ExecuteUpdateAsync(s => s.SetProperty(r => r.HandledAt, now), ct);
            return Results.NoContent();
        });

        // ------------------------------------------------------------------ student cards

        // Every opening is written down.
        support.MapGet("/cards/{userId}/photo", async (string userId, ClaimsPrincipal principal, AppDbContext db, IPhotoStore store, HttpResponse response, CancellationToken ct) =>
        {
            var me = principal.UserId()!;
            if (await Cards(db).AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.Id != me, ct) is not { CardPhoto: { } file }) return Replies.NotFound(Gone);
            db.CardViews.Add(new CardViewEntity { UserId = userId, ViewerId = me, At = DateTime.UtcNow });
            await db.SaveChangesAsync(ct);
            return Photo(store, AccountEndpoints.Cards, file, response, keep: false);
        });

        support.MapPost("/cards/{userId}/decide", async (string userId, SupportCardDecision body, ClaimsPrincipal principal, AppDbContext db, FlowService flow, IPhotoStore store, CancellationToken ct) =>
        {
            if (!body.Ok && !SupportRules.CardReasons.Contains(body.Reason)) return Replies.Invalid("Choose a reason.");
            var me = principal.UserId()!;
            if (await Cards(db).FirstOrDefaultAsync(u => u.Id == userId && u.Id != me, ct) is not { } user) return Replies.NotFound(Gone);
            return await AccountEndpoints.DecideCardAsync(user, body.Ok, body.Reason, db, flow, store, ct) is { } problem ? Replies.Conflict(problem) : Results.NoContent();
        });

        // ------------------------------------------------------------------ refunds

        support.MapPost("/refunds/{id:int}/sent", async (int id, RefundSentRequest body, ClaimsPrincipal principal, AppDbContext db, FlowService flow, IPhotoStore store, CancellationToken ct) =>
        {
            var me = principal.UserId()!;
            if (TaskPhotos.Read(body.Receipt) is not { } photo) return Replies.Invalid("Add a photo of the transfer receipt.");
            if (await Refunds(db).AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.UserId != me, ct) is not { } r) return Replies.NotFound(Gone);

            string? file = await store.SaveAsync(Receipts, photo.Bytes, photo.Extension, ct), link = $"/api/refunds/{id}/receipt", by = me;
            DateTime? now = DateTime.UtcNow;
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            // Only one of two people who press at the same time.
            var first = await Refunds(db).Where(x => x.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.State, RefundState.Sent).SetProperty(x => x.ReceiptFile, file).SetProperty(x => x.Receipt, link)
                .SetProperty(x => x.SentBy, by).SetProperty(x => x.SentAt, now), ct) == 1;
            if (first)
            {
                if (await db.Tasks.FirstOrDefaultAsync(t => t.Id == r.TaskId, ct) is { Refund: not null } task) task.Refund = RefundState.Sent;
                flow.Notify(r.UserId, $"We sent {Fmt.Rp(r.Amount)} for “{r.Title}” to your bank account.", $"tasks/{r.TaskId}", NoticeKind.Payment);
                if (await flow.SaveAsync(ct))
                {
                    await tx.CommitAsync(ct);
                    return Results.NoContent();
                }
            }
            store.Delete(Receipts, file);
            return Replies.Conflict(first ? FlowService.JustChanged : Gone);
        });

        return app;
    }

    // ------------------------------------------------------------------

    private static async Task<List<SupportCase>> ViewAsync(AppDbContext db, List<TaskEntity> tasks, DateTime now, CancellationToken ct)
    {
        var ids = tasks.Select(t => t.Id).ToList();
        var reports = await db.Reports.AsNoTracking().Where(r => ids.Contains(r.TaskId)).OrderBy(r => r.At).ToListAsync(ct);
        var who = tasks.SelectMany(t => new[] { t.RequesterId, t.TaskerId }).Concat(reports.Select(r => r.ReporterId)).OfType<string>().Distinct().ToList();
        var done = await db.Tasks.Where(t => t.Status == JobStatus.Completed && who.Contains(t.TaskerId!)).GroupBy(t => t.TaskerId!).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var people = (await db.Users.AsNoTracking().Where(u => who.Contains(u.Id)).ToListAsync(ct)).ToDictionary(u => u.Id, u => u.ToPerson(done.GetValueOrDefault(u.Id)));

        return [.. tasks.Select(t =>
        {
            var about = reports.Where(r => r.TaskId == t.Id).ToList();
            return new SupportCase(
                ForSupport(t.ToDto(TaskFlow.Support)),
                [.. new[] { t.RequesterId, t.TaskerId }.Concat(about.Select(r => r.ReporterId)).OfType<string>().Distinct().Where(people.ContainsKey).Select(id => people[id])],
                [.. about.Select(r => new ProblemReport { Id = r.Id, TaskId = r.TaskId, FromId = r.ReporterId, Reason = r.Reason, Details = r.Details, At = r.At, Photos = Links(r.Photos) })],
                t.HeldAt ?? about.Where(r => r.HandledAt is null).Select(r => r.At).DefaultIfEmpty(now).Min(),
                TaskFlow.NeedsSupport(t, now), []);
        })];
    }

    /// <summary>Photos go through the support address, which checks that the case is still open.</summary>
    private static TaskItem ForSupport(TaskItem t)
    {
        (t.Photos, t.ProofPhotos, t.NobodyHerePhotos) = (Links(t.Photos), Links(t.ProofPhotos), Links(t.NobodyHerePhotos));
        (t.FixPhotos, t.FixedPhotos) = (Links(t.FixPhotos), Links(t.FixedPhotos));
        return t;
    }

    private static string Link(string photo) => photo.Replace("/api/tasks/", "/api/support/tasks/");
    private static List<string> Links(List<string> photos) => [.. photos.Select(Link)];

    private static IQueryable<ChatMessage> Chat(AppDbContext db, TaskEntity t) => db.Messages.Where(m => m.TaskId == t.Id && m.TaskerId == t.TaskerId);

    private static IResult Photo(IPhotoStore store, string folder, string file, HttpResponse response, bool keep = true)
    {
        if (store.Open(folder, file) is not { } stream) return Replies.NotFound("We can’t find this photo.");
        response.Headers.CacheControl = keep ? TaskPhotos.AskFirst : "no-store";
        response.Headers.XContentTypeOptions = "nosniff";
        return Results.File(stream, ImageKind.ContentTypeOf(file), entityTag: keep ? TaskPhotos.TagOf(file) : null);
    }
}
