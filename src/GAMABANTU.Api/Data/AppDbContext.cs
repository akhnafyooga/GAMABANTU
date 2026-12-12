using System.Text.Json;
using GAMABANTU.Shared;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace GAMABANTU.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    /// <summary>Not "public", which Supabase can publish by itself.</summary>
    public const string Schema = "app";

    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<TaskEntity> Tasks => Set<TaskEntity>();
    public DbSet<ReviewEntity> Reviews => Set<ReviewEntity>();
    public DbSet<NoticeEntity> Notices => Set<NoticeEntity>();
    public DbSet<PayoutEntity> Payouts => Set<PayoutEntity>();
    public DbSet<RefundEntity> Refunds => Set<RefundEntity>();
    public DbSet<ReportEntity> Reports => Set<ReportEntity>();
    public DbSet<CheckoutSession> Checkouts => Set<CheckoutSession>();
    public DbSet<ChatMessage> Messages => Set<ChatMessage>();
    public DbSet<WithdrawalEntity> Withdrawals => Set<WithdrawalEntity>();

    public DbSet<BlockEntity> Blocks => Set<BlockEntity>();

    /// <summary>Open tasks without the ones between two people who blocked each other. Demo people only see the tasks of their own pair.</summary>
    public IQueryable<TaskEntity> OpenTasksFor(string? me)
    {
        var all = DemoAccounts.PairOf(me) is { } pair ? Tasks.Where(t => t.RequesterId.StartsWith(pair)) : Tasks.Where(t => !t.RequesterId.StartsWith(DemoAccounts.Prefix));
        return all.Where(t => t.Status == JobStatus.Open
        && !Blocks.Any(b => (b.ById == me && b.PersonId == t.RequesterId) || (b.PersonId == me && b.ById == t.RequesterId)));
    }

    public async Task<bool> AreBlockedAsync(string? a, string? b, CancellationToken ct) => DemoAccounts.Apart(a, b) ||
        await Blocks.AnyAsync(x => (x.ById == a && x.PersonId == b) || (x.ById == b && x.PersonId == a), ct);

    public DbSet<CardViewEntity> CardViews => Set<CardViewEntity>();

    /// <summary>They lock the sign-in cookies. Kept here so nobody is signed out when the API restarts.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        foreach (var e in ChangeTracker.Entries<TaskEntity>().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            e.Entity.Version++;
            e.Entity.DueAt = TaskFlow.NextMoment(e.Entity);
            e.Entity.EndedAt = AccountRules.IsOver(e.Entity.Status) ? e.Entity.EndedAt ?? DateTime.UtcNow : null;
        }
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder c) => c.Properties<DateTime>().HaveConversion<UtcDates>();

    /// <summary>PostgreSQL only takes UTC, and SQLite forgets that a date was UTC.</summary>
    private sealed class UtcDates() : ValueConverter<DateTime, DateTime>(d => d.ToUniversalTime(), d => DateTime.SpecifyKind(d, DateTimeKind.Utc));

    protected override void OnModelCreating(ModelBuilder b)
    {
        if (Database.IsNpgsql()) b.HasDefaultSchema(Schema);

        b.Entity<UserEntity>(e =>
        {
            e.HasIndex(u => u.Email).IsUnique();
            e.HasIndex(u => u.GoogleSubject).IsUnique();
            e.HasIndex(u => u.Nim).IsUnique();
            e.Property(u => u.GoogleSubject).HasMaxLength(255);
            e.Property(u => u.Id).HasMaxLength(64);
            e.Property(u => u.Email).HasMaxLength(254);
            e.Property(u => u.Name).HasMaxLength(100);
        });

        b.Entity<TaskEntity>(e =>
        {
            e.Property(t => t.Title).HasMaxLength(TaskLimits.TitleMax);
            e.Property(t => t.Details).HasMaxLength(TaskLimits.DetailsMax);
            e.Property(t => t.Location).HasMaxLength(PlaceRules.AreaMax);
            e.Property(t => t.Place).HasConversion(
                p => JsonSerializer.Serialize(p, JsonSerializerOptions.Default),
                s => JsonSerializer.Deserialize<Place>(s, JsonSerializerOptions.Default));
            e.Property(t => t.SupportNote).HasMaxLength(TaskLimits.DetailsMax);
            e.Ignore(t => t.LosesClaimRace);
            e.Property(t => t.Version).IsConcurrencyToken();
            e.HasOne(t => t.Requester).WithMany().HasForeignKey(t => t.RequesterId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(t => t.Tasker).WithMany().HasForeignKey(t => t.TaskerId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(t => new { t.Status, t.CreatedAt });
            e.HasIndex(t => t.RequesterId);
            e.HasIndex(t => t.TaskerId);
            e.HasIndex(t => t.DueAt);
        });

        b.Entity<ReviewEntity>(e =>
        {
            e.HasIndex(r => r.ToId);
            e.HasIndex(r => new { r.TaskId, r.FromId }).IsUnique();
        });

        b.Entity<NoticeEntity>().HasIndex(n => new { n.UserId, n.At });
        b.Entity<PayoutEntity>(e =>
        {
            e.HasIndex(p => p.UserId);
            e.HasIndex(p => p.TaskId).IsUnique(); // A task is paid out once.
        });
        b.Entity<WithdrawalEntity>().HasIndex(w => w.UserId);
        b.Entity<ChatMessage>(e =>
        {
            e.ToTable("Messages");
            e.HasIndex(m => new { m.TaskId, m.TaskerId });
            e.HasOne<TaskEntity>().WithMany().HasForeignKey(m => m.TaskId);
        });
        b.Entity<RefundEntity>(e =>
        {
            e.HasIndex(r => r.UserId);
            e.HasIndex(r => r.CheckoutId).IsUnique();
            e.Property(r => r.CheckoutId).HasMaxLength(64);
            e.Property(r => r.State).IsConcurrencyToken();
            e.Property(r => r.Tries).IsConcurrencyToken();
        });
        b.Entity<ReportEntity>().HasIndex(r => r.TaskId);
        b.Entity<BlockEntity>(e =>
        {
            e.HasKey(x => new { x.ById, x.PersonId });
            e.HasIndex(x => x.PersonId);
            e.HasOne<UserEntity>().WithMany().HasForeignKey(x => x.ById);
            e.HasOne<UserEntity>().WithMany().HasForeignKey(x => x.PersonId);
        });
        b.Entity<CardViewEntity>().HasIndex(v => v.UserId);
        b.Entity<CheckoutSession>(e =>
        {
            e.ToTable("Checkouts");
            e.Property(c => c.Id).HasMaxLength(64);
            e.HasIndex(c => c.TaskId);
            e.Property(c => c.Status).IsConcurrencyToken(); // Two messages about one payment: only the first counts.
        });
    }
}
