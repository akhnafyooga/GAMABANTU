using System.Security.Claims;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Flow;
using GAMABANTU.Api.Storage;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace GAMABANTU.Api.Endpoints;

/// <summary>Everything that changes a task. The rules are in <see cref="TaskFlow"/>, the same table the website uses to show buttons.</summary>
/// <remarks>400 wrong input, 403 not yours or card not checked, 404 no such task, 409 too late.</remarks>
public static class TaskEndpoints
{
    private const int ArrivalTries = 5;

    public static IEndpointRouteBuilder MapTasks(this IEndpointRouteBuilder app, bool testTools)
    {
        var tasks = app.MapGroup("/api/tasks").RequireAuthorization();

        tasks.MapPost("", async (TaskDraft body, ClaimsPrincipal principal, AppDbContext db, IPhotoStore store, CancellationToken ct) =>
        {
            if (await db.Users.FindAsync([principal.UserId()], ct) is not { } me) return Results.Unauthorized();
            if (NotReady(me) is { } no) return no;
            if (Problem(body) is { } wrong) return Replies.Invalid(wrong);

            // One transaction: the photos need the number of the task, and a task without its photos must not stay behind.
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var task = new TaskEntity { Status = JobStatus.Open, CreatedAt = DateTime.UtcNow, RequesterId = me.Id };
            Apply(task, body);
            db.Tasks.Add(task);
            await db.SaveChangesAsync(ct);
            (task.Photos, var problem) = await TaskPhotos.SaveAsync(store, db, task.Id, me.Id, body.Photos, ct);
            if (problem is not null) return Replies.Invalid(problem);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Created($"/api/tasks/{task.Id}", task.ToDto(me.Id));
        });

        tasks.MapPut("/{id:int}", async (int id, TaskDraft body, ClaimsPrincipal principal, AppDbContext db, FlowService flow, IPhotoStore store, CancellationToken ct) =>
        {
            var me = principal.UserId()!;
            if (await flow.FindAsync(id, ct) is not { } t || !t.CanSee(me)) return Replies.NotFound();
            if (t.RequesterId != me) return Replies.Forbidden("Only the person who posted this task can change it.");
            if (!TaskRules.CanEdit(t)) return Replies.Conflict("Someone already claimed this task, so you can’t change it.");
            if (Problem(body) is { } wrong) return Replies.Invalid(wrong);
            var (photos, problem) = await TaskPhotos.SaveAsync(store, db, id, me, body.Photos, ct);
            if (problem is not null) return Replies.Invalid(problem);

            Apply(t, body);
            (t.Photos, t.UpdatedAt) = (photos, DateTime.UtcNow);
            return await flow.SaveAsync(ct) ? Results.Ok(t.ToDto(me)) : Replies.Conflict(FlowService.JustChanged);
        });

        // First claim wins. When two people press at the same moment, only one save goes through.
        tasks.MapPost("/{id:int}/claim", async (int id, ClaimsPrincipal principal, AppDbContext db, FlowService flow, CancellationToken ct) =>
        {
            await flow.RunDueAsync(ct);
            if (await db.Users.FindAsync([principal.UserId()], ct) is not { } me) return Results.Unauthorized();
            if (NotReady(me) is { } no) return no;
            if (await flow.FindAsync(id, ct) is not { } t) return Replies.NotFound();
            if (t.RequesterId == me.Id) return Replies.Forbidden("You can’t claim your own task.");
            if (t.Status == JobStatus.Cancelled) return Replies.Conflict("This task is cancelled.", "NotAvailable");
            if (t.Status != JobStatus.Open) return Replies.Conflict("Someone else claimed this task before you.", "Taken");
            if (t.PastTaskers.Contains(me.Id)) return Replies.Conflict("You can’t claim this job again.", "LeftBefore");
            if (await db.Tasks.CountAsync(x => x.TaskerId == me.Id && x.Status == JobStatus.AwaitingPayment, ct) >= TaskFlow.MaxUnpaidClaims)
                return Replies.Conflict($"You already have {TaskFlow.MaxUnpaidClaims} jobs waiting for payment.", "TooMany");

            if (await flow.MoveAsync(t, FlowAction.Claim, me.Id, null, me, ct) is { } problem) return Replies.Conflict(problem, "NotAvailable");
            return await flow.SaveAsync(ct) ? Results.Ok(t.ToDto(me.Id)) : Replies.Conflict("Someone else claimed this task before you.", "Taken");
        });

        // Every other step that a person can do.
        tasks.MapPost("/{id:int}/actions", async (int id, ActionRequest body, ClaimsPrincipal principal, AppDbContext db, FlowService flow, IPhotoStore store, IMemoryCache cache, CancellationToken ct) =>
        {
            var me = principal.UserId()!;
            await flow.RunDueAsync(ct);
            if (await flow.FindAsync(id, ct) is not { } t || !t.CanSee(me)) return Replies.NotFound();
            if (!t.IsParticipant(me)) return Replies.Forbidden("Only the two people on this task can do that.");
            if (body.Action is FlowAction.Claim or FlowAction.Pay || !TaskFlow.Can(t, body.Action, me, DateTime.UtcNow)) return Replies.Conflict(FlowService.JustChanged);

            var input = body.Input ?? new();
            input = input with { Reason = input.Reason ?? "", Text = input.Text ?? "", Code = input.Code ?? "" };
            if (input.Reason.Length > TaskLimits.ReasonMax) return Replies.Invalid("Choose a reason.");
            if (body.Action == FlowAction.Arrive)
            {
                // Four digits are easy to guess without a limit.
                var tries = cache.GetOrCreate($"arrive-{id}", e => { e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10); return new int[1]; })!;
                if (Interlocked.Increment(ref tries[0]) > ArrivalTries) return Replies.Conflict("Too many wrong codes. Wait 10 minutes and try again.");
            }
            var (photos, problem) = await TaskPhotos.SaveAsync(store, db, id, me, input.Photos, ct);
            problem ??= await flow.MoveAsync(t, body.Action, me, input with { Photos = photos }, t.Tasker, ct);
            if (problem is not null) return Replies.Invalid(problem);
            return await flow.SaveAsync(ct) ? Results.Ok(t.ToDto(me)) : Replies.Conflict(FlowService.JustChanged);
        });

        // "Before" photos: everyone who is signed in and can see the task. The rest: the two people on it. Support sees them through /api/support.
        tasks.MapGet("/{id:int}/photos/{file}", async (int id, string file, ClaimsPrincipal principal, AppDbContext db, IPhotoStore store, HttpResponse response, CancellationToken ct) =>
        {
            var me = principal.UserId();
            var link = TaskPhotos.LinkTo(id, file);
            if (await db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct) is not { } t || !t.CanSee(me)) return Replies.NotFound();
            List<string>[] shared = t.IsParticipant(me) ? [t.Photos, t.ProofPhotos, t.NobodyHerePhotos, t.FixPhotos, t.FixedPhotos] : [t.Photos];
            var allowed = shared.Any(list => list.Contains(link))
                || t.IsParticipant(me) && await db.Messages.AnyAsync(m => m.TaskId == id && m.TaskerId == t.TaskerId && m.Photo == link, ct);
            if (!allowed || store.Open(id.ToString(), file) is not { } stream) return Replies.NotFound("We can’t find this photo.");
            response.Headers.CacheControl = TaskPhotos.AskFirst;
            response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(stream, ImageKind.ContentTypeOf(file), entityTag: TaskPhotos.TagOf(file));
        });

        tasks.MapPost("/{id:int}/reviews", async (int id, ReviewRequest body, ClaimsPrincipal principal, AppDbContext db, FlowService flow, CancellationToken ct) =>
        {
            var me = principal.UserId()!;
            if (await flow.FindAsync(id, ct) is not { } t || !t.CanSee(me)) return Replies.NotFound();
            if (!t.IsParticipant(me)) return Replies.Forbidden("Only the two people on this task can give stars.");
            if (!TaskRules.CanReview(t)) return Replies.Conflict("You can give stars after the job is done.");
            if (body.Stars is < 1 or > 5) return Replies.Invalid("Choose 1 to 5 stars.");
            var comment = body.Comment?.Trim() ?? "";
            if (comment.Length > TaskLimits.ReviewCommentMax) return Replies.Invalid($"Keep the review under {TaskLimits.ReviewCommentMax} letters.");
            if (await db.Reviews.AnyAsync(r => r.TaskId == id && r.FromId == me, ct)) return Replies.Conflict("You already gave stars for this task.");

            var toTasker = t.RequesterId == me;
            var review = new ReviewEntity { TaskId = id, FromId = me, ToId = toTasker ? t.TaskerId! : t.RequesterId, Stars = body.Stars, Comment = comment, At = DateTime.UtcNow };
            db.Reviews.Add(review);
            flow.Notify(review.ToId, $"{FlowService.First(toTasker ? t.Requester : t.Tasker)} left you {body.Stars} {(body.Stars == 1 ? "star" : "stars")} for “{t.Title}”.", toTasker ? $"jobs/{id}" : $"tasks/{id}", NoticeKind.Review);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Two presses at once: the unique index lets only one in.
                if (await db.Reviews.AsNoTracking().AnyAsync(r => r.TaskId == id && r.FromId == me, ct)) return Replies.Conflict("You already gave stars for this task.");
                throw;
            }
            return Results.Created($"/api/tasks/{id}/reviews/{review.Id}", review.ToDto());
        });

        // Until Midtrans is connected (step 9) there is only the test payment.
        tasks.MapPost("/{id:int}/checkout", async (int id, CheckoutRequest body, ClaimsPrincipal principal, AppDbContext db, FlowService flow, CancellationToken ct) =>
        {
            var me = principal.UserId()!;
            if (!testTools) return Replies.Conflict("Payments aren’t open yet.");
            await flow.RunDueAsync(ct);
            if (await flow.FindAsync(id, ct) is not { } t || !t.IsParticipant(me)) return Replies.NotFound();
            var now = DateTime.UtcNow;
            if (!TaskFlow.CanStartCheckout(t, me, now)) return Replies.Conflict("This task can’t be paid any more. Look at it again.");
            if (await db.Checkouts.FirstOrDefaultAsync(c => c.TaskId == id && c.TaskerId == t.TaskerId && c.Status == CheckoutStatus.Pending && c.ExpiresAt > now, ct) is { } open) return Results.Ok(open);

            var transfer = body.Method == PayMethod.VirtualAccount;
            var session = new CheckoutSession
            {
                Id = $"GB-{id}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}", TaskId = id, TaskerId = t.TaskerId, Method = body.Method,
                Bank = !transfer ? null : Catalog.Banks.Contains(body.Bank ?? "") ? body.Bank : "BCA",
                VaNumber = transfer ? $"0000 0000 {id:0000} {t.Price / 1000 % 10000:0000}" : null,
                Amount = t.Price, ExpiresAt = now + Catalog.CheckoutWindow, Status = CheckoutStatus.Pending,
            };
            db.Checkouts.Add(session);
            t.CheckoutUntil = session.ExpiresAt;
            return await flow.SaveAsync(ct) ? Results.Ok(session) : Replies.Conflict(FlowService.JustChanged);
        });

        tasks.MapPost("/{id:int}/checkout/stop", async (int id, ClaimsPrincipal principal, AppDbContext db, FlowService flow, CancellationToken ct) =>
        {
            if (await flow.FindAsync(id, ct) is not { } t || t.RequesterId != principal.UserId()) return Replies.NotFound();
            foreach (var c in await db.Checkouts.Where(c => c.TaskId == id && c.Status == CheckoutStatus.Pending).ToListAsync(ct)) c.Status = CheckoutStatus.Expired;
            t.CheckoutUntil = null;
            return await flow.SaveAsync(ct) ? Results.NoContent() : Replies.Conflict(FlowService.JustChanged);
        });

        return app;
    }

    /// <summary>Posting and claiming need a finished account and a checked card.</summary>
    private static IResult? NotReady(UserEntity me) =>
        !me.Onboarded ? Replies.Forbidden("Finish setting up your account first.")
        : me.CardState != CardState.Checked ? Replies.Forbidden("We have to check your student card first.", "NeedsCard")
        : null;

    private static string? Problem(TaskDraft d)
    {
        var (title, details) = (d.Title?.Trim().Length ?? 0, d.Details?.Trim().Length ?? 0);
        if (title is < TaskLimits.TitleMin or > TaskLimits.TitleMax) return $"Give the task a title of {TaskLimits.TitleMin} to {TaskLimits.TitleMax} letters.";
        if (details is < TaskLimits.DetailsMin or > TaskLimits.DetailsMax) return $"Write {TaskLimits.DetailsMin} to {TaskLimits.DetailsMax} letters about what needs to be done.";
        if (!Enum.IsDefined(d.Category)) return "Choose a category.";
        if (d.Place is not { } p || string.IsNullOrWhiteSpace(p.Area)) return "Choose a place.";
        if (!PlaceRules.InRange(p.Point)) return "The place is too far from Yogyakarta. Check the pin.";
        if (p.Area.Length > PlaceRules.AreaMax || p.Address?.Length > PlaceRules.AddressMax || p.Note?.Length > PlaceRules.NoteMax) return "The address or the note is too long.";
        if (d.NeededBy is not null && TaskFlow.DayProblem(d.NeededBy, DateTime.UtcNow) is { } day) return $"Needed by: {char.ToLowerInvariant(day[0])}{day[1..]}";
        return d.Price is < Catalog.MinPrice or > Catalog.MaxPrice ? $"Set a price between {Fmt.Rp(Catalog.MinPrice)} and {Fmt.Rp(Catalog.MaxPrice)}." : null;
    }

    private static void Apply(TaskEntity t, TaskDraft d)
    {
        (t.Title, t.Details, t.Category, t.Price) = (d.Title.Trim(), d.Details.Trim(), d.Category, d.Price);
        t.Place = new Place(d.Place!.Lat, d.Place.Lng, d.Place.Area.Trim(), d.Place.Address?.Trim() ?? "", d.Place.Note?.Trim() ?? "");
        t.Location = t.Place.Area;
        t.NeededBy = d.NeededBy ?? TaskFlow.Today(DateTime.UtcNow).AddDays(3);
    }
}
