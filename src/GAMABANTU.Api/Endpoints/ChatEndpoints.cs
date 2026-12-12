using System.Security.Claims;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Flow;
using GAMABANTU.Api.Storage;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Endpoints;

/// <summary>The chat of a task. Only the requester and the current Tasker get in; a new Tasker starts with an empty one.</summary>
public static class ChatEndpoints
{
    private const int Shown = 200;

    public static IEndpointRouteBuilder MapChat(this IEndpointRouteBuilder app)
    {
        var chat = app.MapGroup("/api/tasks/{id:int}/messages").RequireAuthorization();

        chat.MapGet("", async (int id, ClaimsPrincipal principal, AppDbContext db, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            if (await FindAsync(db, id, principal.UserId()!, ct) is not { } t) return Replies.NotFound("We can’t find this chat.");
            var newest = await Thread(db, t).AsNoTracking().OrderByDescending(m => m.Id).Take(Shown).ToListAsync(ct);
            newest.Reverse();
            return Results.Ok(newest);
        });

        chat.MapPost("", async (int id, MessageRequest body, ClaimsPrincipal principal, AppDbContext db, FlowService flow, IPhotoStore store, CancellationToken ct) =>
        {
            var me = principal.UserId()!;
            if (await FindAsync(db, id, me, ct) is not { } t) return Replies.NotFound("We can’t find this chat.");
            if (!ChatRules.CanWrite(t)) return Replies.Conflict("This task is over, so you can’t send new messages.");
            if (ChatRules.Clean(body.Text, t.Status, body.Photo is not null) is not { } text) return Replies.Invalid($"Write 1 to {ChatRules.MaxLength} letters.");

            string? photo = null;
            if (body.Photo is not null)
            {
                if (!ChatRules.CanSendPhoto(t, flow.TestMode)) return Replies.Conflict("You can send photos after the task is paid.");
                if (TaskPhotos.Read(body.Photo) is not { } image) return Replies.Invalid(TaskPhotos.NotAPhoto);
                photo = TaskPhotos.LinkTo(id, await store.SaveAsync(id.ToString(), image.Bytes, image.Extension, ct));
            }

            var message = new ChatMessage { TaskId = id, TaskerId = t.TaskerId!, SenderId = me, Text = text, Photo = photo, At = DateTime.UtcNow };
            db.Messages.Add(message);

            // One notification per chat until it is read, however many messages come in.
            var (to, href) = (me == t.RequesterId ? t.TaskerId! : t.RequesterId, Href(id));
            if (await db.Notices.FirstOrDefaultAsync(n => n.UserId == to && n.Href == href && !n.Read, ct) is { } waiting) waiting.At = message.At;
            else flow.Notify(to, $"New message from {FlowService.First(me == t.RequesterId ? t.Requester : t.Tasker)} about “{t.Title}”.", href, NoticeKind.Info);

            await db.SaveChangesAsync(ct);
            return Results.Ok(message);
        });

        chat.MapPost("/read", async (int id, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            var (me, href) = (principal.UserId()!, Href(id));
            if (await FindAsync(db, id, me, ct) is not { } t) return Replies.NotFound("We can’t find this chat.");
            await Thread(db, t).Where(m => m.SenderId != me && !m.Read).ExecuteUpdateAsync(s => s.SetProperty(m => m.Read, true), ct);
            await db.Notices.Where(n => n.UserId == me && n.Href == href && !n.Read).ExecuteUpdateAsync(s => s.SetProperty(n => n.Read, true), ct);
            return Results.NoContent();
        });

        return app;
    }

    private static string Href(int taskId) => $"messages/{taskId}";

    /// <summary>Null when the task doesn't exist or this person has no chat on it. Both look the same from outside.</summary>
    private static async Task<TaskEntity?> FindAsync(AppDbContext db, int id, string me, CancellationToken ct) =>
        await db.Tasks.AsNoTracking().Include(t => t.Requester).Include(t => t.Tasker).FirstOrDefaultAsync(t => t.Id == id, ct) is { } t && ChatRules.CanRead(t, me) ? t : null;

    private static IQueryable<ChatMessage> Thread(AppDbContext db, TaskEntity t) => db.Messages.Where(m => m.TaskId == t.Id && m.TaskerId == t.TaskerId);
}
