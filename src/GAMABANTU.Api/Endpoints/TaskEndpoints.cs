using System.Security.Claims;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Storage;
using GAMABANTU.Shared;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Endpoints;

/// <summary>
/// Task lifecycle writes and the signed-in user's own lists. Each action checks who is calling,
/// then the matching rule in <see cref="TaskRules"/>, the same rules the client uses to show buttons.
/// </summary>
/// <remarks>
/// Status codes: 400 invalid input, 403 not your task or account not set up, 404 no such task,
/// 409 the task's status doesn't allow it (including losing a claim race).
/// </remarks>
public static class TaskEndpoints
{
    public static IEndpointRouteBuilder MapTasks(this IEndpointRouteBuilder app)
    {
        var tasks = app.MapGroup("/api/tasks").RequireAuthorization();

        tasks.MapPost("", async (TaskDraft body, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await db.Users.FindAsync([principal.UserId()], ct) is not { } me) return Results.Unauthorized();
            if (!me.Onboarded) return Forbidden("Finish setting up your account first.");
            if (Check(body) is { Count: > 0 } errors) return Results.ValidationProblem(errors);

            var task = new TaskEntity { Status = JobStatus.Open, CreatedAt = DateTime.UtcNow, RequesterId = me.Id };
            Apply(task, body);
            db.Tasks.Add(task);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/tasks/{task.Id}", task.ToDto());
        });

        tasks.MapPut("/{id:int}", async (int id, TaskDraft body, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await LoadAsync(db, id, ct) is not { } t) return Results.NotFound();
            if (t.RequesterId != principal.UserId()) return NotRequester;
            if (!TaskRules.CanEdit(t.ToDto())) return Conflict("Someone already claimed this task, so it can't be edited.");
            if (Check(body) is { Count: > 0 } errors) return Results.ValidationProblem(errors);

            Apply(t, body);
            t.UpdatedAt = DateTime.UtcNow;
            return await SaveAsync(db, ct) ?? Results.Ok(t.ToDto());
        });

        tasks.MapPost("/{id:int}/cancel", async (int id, ReasonRequest body, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await LoadAsync(db, id, ct) is not { } t) return Results.NotFound();
            if (t.RequesterId != principal.UserId()) return NotRequester;
            if (!TaskRules.CanCancel(t.ToDto())) return Conflict("A paid task can't be cancelled. Report a problem instead.");
            if (Reason(body.Reason) is not { } reason) return Invalid("reason", "Choose a reason.");

            t.Status = JobStatus.Cancelled;
            t.CancelReason = reason;
            t.UpdatedAt = DateTime.UtcNow;
            if (t.TaskerId is { } tasker)
                Notify(db, tasker, $"{First(t.Requester)} cancelled “{t.Title}”. You don't need to do it.", $"jobs/{t.Id}", NoticeKind.Info);
            return await SaveAsync(db, ct) ?? Results.Ok(t.ToDto());
        });

        // First claim wins: one conditional UPDATE, so two Taskers can't both get the job.
        tasks.MapPost("/{id:int}/claim", async (int id, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await db.Users.FindAsync([principal.UserId()], ct) is not { } me) return Results.Unauthorized();
            if (!me.Onboarded) return Forbidden("Finish setting up your account first.");

            var now = DateTime.UtcNow;
            var claimed = await db.Tasks
                .Where(t => t.Id == id && t.Status == JobStatus.Open && t.TaskerId == null && t.RequesterId != me.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.Status, JobStatus.AwaitingPayment)
                    .SetProperty(t => t.TaskerId, me.Id)
                    .SetProperty(t => t.UpdatedAt, now), ct);

            var task = await db.Tasks.AsNoTracking().Include(t => t.Requester).FirstOrDefaultAsync(t => t.Id == id, ct);
            if (task is null) return Results.NotFound();
            if (claimed == 0)
            {
                return task.RequesterId == me.Id
                    ? Forbidden("You can't claim your own task.")
                    : Conflict(task.TaskerId is null ? "This task is no longer available." : "Someone else claimed this task first.");
            }

            Notify(db, me.Id, $"You claimed “{task.Title}”. We'll tell you when {First(task.Requester)} has paid.", $"jobs/{id}", NoticeKind.Claim);
            Notify(db, task.RequesterId, $"{First(me)} claimed “{task.Title}”. Pay {Fmt.Rp(task.Price)} so the work can start.", $"tasks/{id}", NoticeKind.Claim);
            await db.SaveChangesAsync(ct);
            return Results.Ok(task.ToDto());
        });

        tasks.MapPost("/{id:int}/release", async (int id, ReasonRequest body, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await LoadAsync(db, id, ct) is not { } t) return Results.NotFound();
            if (t.TaskerId is null || t.TaskerId != principal.UserId()) return NotTasker;
            if (!TaskRules.CanRelease(t.ToDto())) return Conflict("The requester has paid, so this job can't be released. Report a problem instead.");
            if (Reason(body.Reason) is not { } reason) return Invalid("reason", "Choose a reason.");

            var tasker = t.Tasker;
            t.Status = JobStatus.Open;
            t.TaskerId = null;
            t.UpdatedAt = DateTime.UtcNow;
            Notify(db, t.RequesterId, $"{First(tasker)} released “{t.Title}” ({reason}). It's open for other Taskers again.", $"tasks/{t.Id}", NoticeKind.Claim);
            return await SaveAsync(db, ct) ?? Results.Ok(t.ToDto());
        });

        // multipart/form-data: "photos" (1–2 JPEG, PNG or WebP images) and "note".
        tasks.MapPost("/{id:int}/proof", async (int id, HttpRequest request, ClaimsPrincipal principal, AppDbContext db, IProofStore store, CancellationToken ct) =>
        {
            if (await LoadAsync(db, id, ct) is not { } t) return Results.NotFound();
            if (t.TaskerId is null || t.TaskerId != principal.UserId()) return NotTasker;
            if (!TaskRules.CanSubmitProof(t.ToDto()))
                return Conflict(t.ProofSubmitted ? "Proof was already sent for this job." : "You can send proof once the requester has paid.");
            if (!request.HasFormContentType) return Results.Problem("Send the photos as multipart/form-data.", statusCode: StatusCodes.Status415UnsupportedMediaType);

            var form = await request.ReadFormAsync(ct);
            var files = form.Files.GetFiles("photos");
            if (files.Count is 0 or > TaskLimits.ProofPhotosMax) return Invalid("photos", "Add one or two photos.");
            var note = form["note"].ToString().Trim();
            if (note.Length > TaskLimits.ProofNoteMax) return Invalid("note", $"Keep the note under {TaskLimits.ProofNoteMax} characters.");

            var images = new List<(byte[] Bytes, string Extension)>();
            foreach (var file in files)
            {
                if (file.Length > TaskLimits.ProofPhotoBytesMax) return Invalid("photos", "Each photo must be 5 MB or smaller.");
                using var buffer = new MemoryStream();
                await file.CopyToAsync(buffer, ct);
                var bytes = buffer.ToArray();
                if (ImageKind.Detect(bytes) is not { } kind) return Invalid("photos", "Photos must be JPEG, PNG or WebP images.");
                images.Add((bytes, kind.Extension));
            }

            var urls = new List<string>();
            foreach (var (bytes, ext) in images) urls.Add($"/api/tasks/{id}/proof/{await store.SaveAsync(id, bytes, ext, ct)}");

            t.ProofPhotos = urls;
            t.ProofNote = note;
            t.ProofSubmitted = true;
            t.UpdatedAt = DateTime.UtcNow;
            Notify(db, t.RequesterId, $"{First(t.Tasker)} sent photos for “{t.Title}”. Check them and confirm.", $"tasks/{t.Id}", NoticeKind.Proof);
            return await SaveAsync(db, ct) ?? Results.Ok(t.ToDto());
        }).WithMetadata(new RequestSizeLimitAttribute(TaskLimits.ProofPhotosMax * TaskLimits.ProofPhotoBytesMax + 64 * 1024));

        // Proof photos are visible to the two people on the task only.
        tasks.MapGet("/{id:int}/proof/{file}", async (int id, string file, ClaimsPrincipal principal, AppDbContext db, IProofStore store, HttpResponse response, CancellationToken ct) =>
        {
            if (await db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct) is not { } t || !IsParticipant(t, principal.UserId())) return Results.NotFound();
            if (store.Open(id, file) is not { } stream) return Results.NotFound();
            response.Headers.CacheControl = "private, max-age=86400";
            return Results.File(stream, ImageKind.ContentTypeOf(file));
        });

        // Releases the escrowed payment to the Tasker.
        tasks.MapPost("/{id:int}/confirm", async (int id, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await LoadAsync(db, id, ct) is not { } t) return Results.NotFound();
            if (t.RequesterId != principal.UserId()) return NotRequester;
            if (!TaskRules.CanConfirm(t.ToDto()) || t.TaskerId is null) return Conflict("Only a paid task that's in progress can be confirmed.");

            var now = DateTime.UtcNow;
            t.Status = JobStatus.Completed;
            t.CompletedAt = now;
            t.UpdatedAt = now;
            // Withdrawals must skip payouts whose task has an open problem report.
            db.Payouts.Add(new PayoutEntity { UserId = t.TaskerId, TaskId = t.Id, Title = t.Title, Amount = t.Price, At = now });
            Notify(db, t.RequesterId, $"Payment for “{t.Title}” was released to {First(t.Tasker)}. Leave a review to help other students.", $"tasks/{t.Id}", NoticeKind.Payout);
            Notify(db, t.TaskerId, $"{First(t.Requester)} confirmed “{t.Title}”. {Fmt.Rp(t.Price)} was added to your earnings.", "earnings", NoticeKind.Payout);
            return await SaveAsync(db, ct) ?? Results.Ok(t.ToDto());
        });

        tasks.MapPost("/{id:int}/reviews", async (int id, ReviewRequest body, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await LoadAsync(db, id, ct) is not { } t) return Results.NotFound();
            var me = principal.UserId();
            if (!IsParticipant(t, me)) return Forbidden("Only the requester and the Tasker can review this task.");
            if (!TaskRules.CanReview(t.ToDto())) return Conflict("You can review a task once it's completed.");
            if (body.Stars is < 1 or > 5) return Invalid("stars", "Choose 1 to 5 stars.");
            var comment = body.Comment?.Trim() ?? "";
            if (comment.Length > TaskLimits.ReviewCommentMax) return Invalid("comment", $"Keep the review under {TaskLimits.ReviewCommentMax} characters.");
            if (await db.Reviews.AnyAsync(r => r.TaskId == id && r.FromId == me, ct)) return Conflict("You already reviewed this task.");

            var toTasker = t.RequesterId == me;
            var review = new ReviewEntity { TaskId = id, FromId = me!, ToId = toTasker ? t.TaskerId! : t.RequesterId, Stars = body.Stars, Comment = comment, At = DateTime.UtcNow };
            db.Reviews.Add(review);
            var from = toTasker ? t.Requester : t.Tasker;
            Notify(db, review.ToId, $"{First(from)} left you {body.Stars} {(body.Stars == 1 ? "star" : "stars")} for “{t.Title}”.", toTasker ? $"jobs/{id}" : $"tasks/{id}", NoticeKind.Review);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Two submits at once: the unique (TaskId, FromId) index lets only one in.
                if (await db.Reviews.AsNoTracking().AnyAsync(r => r.TaskId == id && r.FromId == me, ct)) return Conflict("You already reviewed this task.");
                throw;
            }
            return Results.Created($"/api/tasks/{id}/reviews/{review.Id}", review.ToDto());
        });

        tasks.MapPost("/{id:int}/reports", async (int id, ReportRequest body, ClaimsPrincipal principal, AppDbContext db, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (await LoadAsync(db, id, ct) is not { } t) return Results.NotFound();
            var me = principal.UserId()!;
            if (!IsParticipant(t, me)) return Forbidden("Only the requester and the Tasker can report a problem with this task.");
            if (!TaskRules.CanReport(t.ToDto()))
                return Conflict(t.ProblemReported ? "A problem is already reported for this task. Support will contact you." : "Problems can be reported once someone has claimed the task.");
            if (Reason(body.Reason) is not { } reason) return Invalid("reason", "Choose what went wrong.");
            var details = body.Details?.Trim() ?? "";
            if (details.Length is < TaskLimits.ReportDetailsMin or > TaskLimits.ReportDetailsMax) return Invalid("details", "Describe what happened.");

            var report = new ReportEntity { TaskId = id, ReporterId = me, Reason = reason, Details = details, At = DateTime.UtcNow };
            db.Reports.Add(report);
            t.ProblemReported = true;
            t.UpdatedAt = report.At;
            Notify(db, me, $"We got your report about “{t.Title}”. Support will reply on WhatsApp within one working day.", t.RequesterId == me ? $"tasks/{id}" : $"jobs/{id}", NoticeKind.Support);
            if (await SaveAsync(db, ct) is { } conflict) return conflict;

            // No support inbox yet: the log is where reports surface.
            logs.CreateLogger("GAMABANTU.Reports").LogWarning("Problem report {ReportId} on task {TaskId} by {UserId}: {Reason}", report.Id, id, me, reason);
            return Results.Created($"/api/tasks/{id}/reports/{report.Id}", new { report.Id });
        });

        // The other person's WhatsApp, only once escrow holds the money (TaskRules.ContactUnlocked).
        tasks.MapGet("/{id:int}/contact", async (int id, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await LoadAsync(db, id, ct, track: false) is not { } t) return Results.NotFound();
            var me = principal.UserId();
            if (!IsParticipant(t, me)) return Results.NotFound();
            if (!TaskRules.ContactUnlocked(t.ToDto())) return Forbidden("WhatsApp unlocks once the payment is held in escrow.");
            var other = t.RequesterId == me ? t.Tasker! : t.Requester!;
            return Results.Ok(new ContactView(other.Id, other.Name, other.WhatsApp));
        });

        var mine = app.MapGroup("/api/me").RequireAuthorization();

        // Tasks I posted.
        mine.MapGet("/tasks", async (ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            var me = principal.UserId();
            var list = await db.Tasks.AsNoTracking().Where(t => t.RequesterId == me).OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt).ToListAsync(ct);
            return list.Select(t => t.ToDto());
        });

        // Jobs I claimed.
        mine.MapGet("/jobs", async (ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            var me = principal.UserId();
            var list = await db.Tasks.AsNoTracking().Where(t => t.TaskerId == me).OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt).ToListAsync(ct);
            return list.Select(t => t.ToDto());
        });

        // Reviews I wrote, so the client knows which tasks still need one.
        mine.MapGet("/reviews", async (ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            var me = principal.UserId();
            var list = await db.Reviews.AsNoTracking().Where(r => r.FromId == me).OrderByDescending(r => r.At).ToListAsync(ct);
            return list.Select(r => r.ToDto());
        });

        return app;
    }

    public static bool IsParticipant(TaskEntity t, string? userId) =>
        userId is not null && (t.RequesterId == userId || t.TaskerId == userId);

    private static Task<TaskEntity?> LoadAsync(AppDbContext db, int id, CancellationToken ct, bool track = true)
    {
        var query = db.Tasks.Include(t => t.Requester).Include(t => t.Tasker);
        return (track ? query : query.AsNoTracking()).FirstOrDefaultAsync(t => t.Id == id, ct);
    }

    private static Dictionary<string, string[]> Check(TaskDraft d)
    {
        var errors = new Dictionary<string, string[]>();
        var title = d.Title?.Trim() ?? "";
        var details = d.Details?.Trim() ?? "";
        if (title.Length is < TaskLimits.TitleMin or > TaskLimits.TitleMax) errors["title"] = [$"Give the task a title ({TaskLimits.TitleMin}–{TaskLimits.TitleMax} characters)."];
        if (details.Length is < TaskLimits.DetailsMin or > TaskLimits.DetailsMax) errors["details"] = [$"Add details ({TaskLimits.DetailsMin}–{TaskLimits.DetailsMax} characters)."];
        if (!Enum.IsDefined(d.Category)) errors["category"] = ["Choose a category."];
        if (!Catalog.Spots.Any(s => s.Name == d.Location)) errors["location"] = ["Choose a spot on the campus map."];
        if (d.Price is < Catalog.MinPrice or > Catalog.MaxPrice) errors["price"] = [$"Set a price between {Fmt.Rp(Catalog.MinPrice)} and {Fmt.Rp(Catalog.MaxPrice)}."];
        return errors;
    }

    private static void Apply(TaskEntity t, TaskDraft d)
    {
        t.Title = d.Title.Trim();
        t.Details = d.Details.Trim();
        t.Category = d.Category;
        t.Location = d.Location;
        t.Price = d.Price;
    }

    private static string? Reason(string? reason) =>
        reason?.Trim() is { Length: > 0 and <= TaskLimits.ReasonMax } r ? r : null;

    private static void Notify(AppDbContext db, string userId, string text, string href, NoticeKind kind) =>
        db.Notices.Add(new NoticeEntity { UserId = userId, Text = text, Href = href, Kind = kind, At = DateTime.UtcNow });

    private static string First(UserEntity? u) => u?.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Someone";

    /// <summary>Saves, or returns 409 when another request changed the task's status since it was read.</summary>
    private static async Task<IResult?> SaveAsync(AppDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict("This task just changed. Reload it and try again.");
        }
    }

    private static IResult NotRequester => Forbidden("Only the person who posted this task can do that.");
    private static IResult NotTasker => Forbidden("Only the Tasker on this job can do that.");

    private static IResult Forbidden(string message) => Results.Problem(message, statusCode: StatusCodes.Status403Forbidden);
    private static IResult Conflict(string message) => Results.Problem(message, statusCode: StatusCodes.Status409Conflict);
    private static IResult Invalid(string field, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
