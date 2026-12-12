using GAMABANTU.Api.Data;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Storage;

/// <summary>Photos of a task are evidence. They're deleted 90 days after it ends, but not while a report or a refund is open.</summary>
public sealed class OldPhotos(AppDbContext db, IPhotoStore store, ILogger<OldPhotos> log)
{
    private const int AtOnce = 50;

    public async Task DeleteAsync(CancellationToken ct)
    {
        var before = DateTime.UtcNow - TaskLimits.PhotosKept;

        for (var last = 0; ;)
        {
            var ids = await db.Tasks.AsNoTracking()
                .Where(t => t.Id > last && t.PhotosDeletedAt == null && (t.Status == JobStatus.Completed || t.Status == JobStatus.Cancelled)
                    && (t.EndedAt ?? t.CompletedAt ?? t.UpdatedAt ?? t.CreatedAt) < before
                    && !db.Reports.Any(r => r.TaskId == t.Id && r.HandledAt == null)
                    && !db.Refunds.Any(r => r.TaskId == t.Id && r.State != RefundState.Sent))
                .OrderBy(t => t.Id).Select(t => t.Id).Take(AtOnce).ToListAsync(ct);
            foreach (var id in ids) await OneTaskAsync(id, ct);
            if (ids.Count < AtOnce) break;
            last = ids[^1];
        }

        // The receipt of a refund shows a bank account.
        foreach (var r in await db.Refunds.AsNoTracking().Where(r => r.ReceiptFile != null && r.SentAt < before).ToListAsync(ct))
            if (await store.DeleteAsync(Endpoints.SupportEndpoints.Receipts, r.ReceiptFile!, ct))
                await db.Refunds.Where(x => x.Id == r.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ReceiptFile, (string?)null).SetProperty(x => x.Receipt, (string?)null), ct);
    }

    /// <summary>Every photo that belongs to a task. False when one couldn't be deleted.</summary>
    public static async Task<bool> DeleteFilesAsync(AppDbContext db, IPhotoStore store, TaskEntity t, CancellationToken ct)
    {
        var messages = await db.Messages.AsNoTracking().Where(m => m.TaskId == t.Id && m.Photo != null).Select(m => m.Photo!).ToListAsync(ct);
        var reports = await db.Reports.AsNoTracking().Where(r => r.TaskId == t.Id).ToListAsync(ct);
        string[] links = [.. t.Photos, .. t.ProofPhotos, .. t.NobodyHerePhotos, .. t.FixPhotos, .. t.FixedPhotos, .. messages, .. reports.SelectMany(r => r.Photos)];
        foreach (var link in links.Distinct())
            if (!await store.DeleteAsync(t.Id.ToString(), TaskPhotos.FileOf(link), ct)) return false;
        return true;
    }

    private async Task OneTaskAsync(int id, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var t = await db.Tasks.FirstAsync(t => t.Id == id, ct);
        var messages = await db.Messages.Where(m => m.TaskId == id && m.Photo != null).ToListAsync(ct);
        var reports = await db.Reports.Where(r => r.TaskId == id).ToListAsync(ct);

        // Files first. When one can't be deleted, the links stay and the next round tries again.
        if (!await DeleteFilesAsync(db, store, t, ct)) return;

        (t.Photos, t.ProofPhotos, t.NobodyHerePhotos, t.FixPhotos, t.FixedPhotos) = ([], [], [], [], []);
        t.PhotosDeletedAt = DateTime.UtcNow;
        foreach (var m in messages)
        {
            m.Photo = null;
            if (m.Text.Length == 0) m.Text = "Photo deleted";
        }
        foreach (var r in reports) r.Photos = [];
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            log.LogInformation("Task {Id} changed just now. Its photo links go in the next round.", id);
        }
    }
}

/// <summary>Looks when the API starts and then twice a day.</summary>
public sealed class OldPhotosWorker(IServiceScopeFactory scopes, ILogger<OldPhotosWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(12));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<OldPhotos>().DeleteAsync(ct);
                await scope.ServiceProvider.GetRequiredService<OldDemos>().DeleteAsync(ct);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                log.LogError(e, "Deleting old photos failed. The next round tries again.");
            }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }
}
