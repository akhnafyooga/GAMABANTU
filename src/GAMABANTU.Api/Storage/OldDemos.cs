using GAMABANTU.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Storage;

/// <summary>Deletes demo people with everything they did, two days after they started.</summary>
public sealed class OldDemos(AppDbContext db, IPhotoStore store)
{
    public async Task DeleteAsync(CancellationToken ct)
    {
        var before = DateTime.UtcNow - DemoAccounts.Kept;
        var old = await db.Users.AsNoTracking().Where(u => u.Id.StartsWith(DemoAccounts.Prefix) && u.JoinedAt < before).Select(u => u.Id).ToListAsync(ct);
        foreach (var pair in old.GroupBy(DemoAccounts.PairOf)) await OnePairAsync([.. pair], ct);
    }

    private async Task OnePairAsync(List<string> people, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var tasks = await db.Tasks.AsNoTracking().Where(t => people.Contains(t.RequesterId)).ToListAsync(ct);
        var ids = tasks.Select(t => t.Id).ToList();

        // Files first. When one can't be deleted, the rows stay and the next round tries again.
        foreach (var t in tasks)
            if (!await OldPhotos.DeleteFilesAsync(db, store, t, ct)) return;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Messages.Where(m => ids.Contains(m.TaskId)).ExecuteDeleteAsync(ct);
        await db.Reports.Where(r => ids.Contains(r.TaskId)).ExecuteDeleteAsync(ct);
        await db.Checkouts.Where(c => ids.Contains(c.TaskId)).ExecuteDeleteAsync(ct);
        await db.Refunds.Where(r => people.Contains(r.UserId)).ExecuteDeleteAsync(ct);
        await db.Payouts.Where(p => people.Contains(p.UserId)).ExecuteDeleteAsync(ct);
        await db.Withdrawals.Where(w => people.Contains(w.UserId)).ExecuteDeleteAsync(ct);
        await db.Reviews.Where(r => people.Contains(r.FromId) || people.Contains(r.ToId)).ExecuteDeleteAsync(ct);
        await db.Notices.Where(n => people.Contains(n.UserId)).ExecuteDeleteAsync(ct);
        await db.Blocks.Where(b => people.Contains(b.ById) || people.Contains(b.PersonId)).ExecuteDeleteAsync(ct);
        await db.Tasks.Where(t => ids.Contains(t.Id)).ExecuteDeleteAsync(ct);
        await db.Users.Where(u => people.Contains(u.Id)).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
    }
}
