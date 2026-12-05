using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<TaskEntity> Tasks => Set<TaskEntity>();
    public DbSet<ReviewEntity> Reviews => Set<ReviewEntity>();
    public DbSet<NoticeEntity> Notices => Set<NoticeEntity>();
    public DbSet<PayoutEntity> Payouts => Set<PayoutEntity>();
    public DbSet<ReportEntity> Reports => Set<ReportEntity>();
    public DbSet<CheckoutEntity> Checkouts => Set<CheckoutEntity>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<UserEntity>(e =>
        {
            e.HasIndex(u => u.Email).IsUnique();
            e.HasIndex(u => u.GoogleSubject).IsUnique();
            e.Property(u => u.GoogleSubject).HasMaxLength(255);
            e.Property(u => u.Id).HasMaxLength(64);
            e.Property(u => u.Email).HasMaxLength(254);
            e.Property(u => u.Name).HasMaxLength(100);
            e.Property(u => u.WhatsApp).HasMaxLength(16);
        });

        b.Entity<TaskEntity>(e =>
        {
            e.Property(t => t.Title).HasMaxLength(70);
            e.Property(t => t.Details).HasMaxLength(500);
            e.Property(t => t.Location).HasMaxLength(60);
            // Every status change is checked against the status it was read with, so two writes can't both win.
            e.Property(t => t.Status).IsConcurrencyToken();
            e.HasOne(t => t.Requester).WithMany().HasForeignKey(t => t.RequesterId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(t => t.Tasker).WithMany().HasForeignKey(t => t.TaskerId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(t => new { t.Status, t.CreatedAt });
            e.HasIndex(t => t.RequesterId);
            e.HasIndex(t => t.TaskerId);
        });

        b.Entity<ReviewEntity>(e =>
        {
            e.HasIndex(r => r.ToId);
            e.HasIndex(r => new { r.TaskId, r.FromId }).IsUnique();
        });

        b.Entity<NoticeEntity>().HasIndex(n => new { n.UserId, n.At });
        b.Entity<PayoutEntity>().HasIndex(p => p.UserId);
        b.Entity<ReportEntity>().HasIndex(r => r.TaskId);
        b.Entity<CheckoutEntity>().Property(c => c.Id).HasMaxLength(64);
    }
}
