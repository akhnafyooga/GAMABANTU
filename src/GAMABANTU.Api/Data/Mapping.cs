using GAMABANTU.Shared;

namespace GAMABANTU.Api.Data;

public static class Mapping
{
    public static TaskItem ToDto(this TaskEntity t) => new()
    {
        Id = t.Id, Title = t.Title, Details = t.Details, Category = t.Category, Location = t.Location, Price = t.Price,
        Status = t.Status, CreatedAt = t.CreatedAt, UpdatedAt = t.UpdatedAt, PaidAt = t.PaidAt, CompletedAt = t.CompletedAt,
        RequesterId = t.RequesterId, TaskerId = t.TaskerId, PaidWith = t.PaidWith, ProofPhotos = [.. t.ProofPhotos],
        ProofNote = t.ProofNote, ProofSubmitted = t.ProofSubmitted, CancelReason = t.CancelReason, ProblemReported = t.ProblemReported,
    };

    /// <summary>The signed-in user's own account.</summary>
    public static UserAccount ToAccount(this UserEntity u) => new()
    {
        Id = u.Id, Name = u.Name, Email = u.Email, WhatsApp = u.WhatsApp, Faculty = u.Faculty, Mode = u.Mode, Onboarded = u.Onboarded, JoinedAt = u.JoinedAt,
        Prefs = new NotificationPrefs { Payments = u.NotifyPayments, Claims = u.NotifyClaims, Payouts = u.NotifyPayouts, NearbyJobs = u.NotifyNearbyJobs },
        Payout = u.PayoutBank is null ? null : new PayoutAccount { Bank = u.PayoutBank, AccountNumber = u.PayoutAccountNumber ?? "", AccountName = u.PayoutAccountName ?? "" },
    };

    public static Review ToDto(this ReviewEntity r) => new()
    {
        Id = r.Id, TaskId = r.TaskId ?? 0, FromId = r.FromId, ToId = r.ToId, Stars = r.Stars, Comment = r.Comment, At = r.At,
    };

    /// <summary>Public view of a person. The WhatsApp number is never included here; see the contact rule in TaskRules.</summary>
    public static Person ToPerson(this UserEntity u, int tasksDone) => new()
    {
        Id = u.Id, Name = u.Name, Faculty = u.Faculty, JoinedAt = u.JoinedAt, TasksDone = tasksDone,
    };
}
