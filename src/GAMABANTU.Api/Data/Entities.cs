using GAMABANTU.Shared;

namespace GAMABANTU.Api.Data;

public sealed class UserEntity
{
    public string Id { get; set; } = "";
    public string Email { get; set; } = "";
    /// <summary>Google's stable account id ("sub"). Null for seeded users until they first sign in.</summary>
    public string? GoogleSubject { get; set; }
    public string Name { get; set; } = "";
    public string Faculty { get; set; } = "UGM student";
    public string WhatsApp { get; set; } = "";
    public StartMode Mode { get; set; } = StartMode.Both;
    public bool Onboarded { get; set; }
    public DateTime JoinedAt { get; set; }

    public bool NotifyPayments { get; set; } = true;
    public bool NotifyClaims { get; set; } = true;
    public bool NotifyPayouts { get; set; } = true;
    public bool NotifyNearbyJobs { get; set; }

    public string? PayoutBank { get; set; }
    public string? PayoutAccountNumber { get; set; }
    public string? PayoutAccountName { get; set; }
}

public sealed class TaskEntity
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Details { get; set; } = "";
    public Category Category { get; set; }
    public string Location { get; set; } = "";
    public int Price { get; set; }
    public JobStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    public string RequesterId { get; set; } = "";
    public UserEntity? Requester { get; set; }
    public string? TaskerId { get; set; }
    public UserEntity? Tasker { get; set; }

    public PayMethod? PaidWith { get; set; }
    public List<string> ProofPhotos { get; set; } = [];
    public string ProofNote { get; set; } = "";
    public bool ProofSubmitted { get; set; }
    public string? CancelReason { get; set; }
    public bool ProblemReported { get; set; }
}

public sealed class ReviewEntity
{
    public int Id { get; set; }
    /// <summary>Null for reviews imported from before the task history existed.</summary>
    public int? TaskId { get; set; }
    public string FromId { get; set; } = "";
    public string ToId { get; set; } = "";
    public int Stars { get; set; }
    public string Comment { get; set; } = "";
    public DateTime At { get; set; }
}

public sealed class NoticeEntity
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public string Text { get; set; } = "";
    public string Href { get; set; } = "";
    public NoticeKind Kind { get; set; }
    public DateTime At { get; set; }
    public bool Read { get; set; }
}

public sealed class PayoutEntity
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public int? TaskId { get; set; }
    public string Title { get; set; } = "";
    public int Amount { get; set; }
    public DateTime At { get; set; }
    public bool Withdrawn { get; set; }
}

public sealed class ReportEntity
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public string ReporterId { get; set; } = "";
    public string Reason { get; set; } = "";
    public string Details { get; set; } = "";
    public DateTime At { get; set; }
    public bool Resolved { get; set; }
}

public sealed class CheckoutEntity
{
    public string Id { get; set; } = "";
    public int TaskId { get; set; }
    public PayMethod Method { get; set; }
    public string? Bank { get; set; }
    public string? VaNumber { get; set; }
    public string? QrString { get; set; }
    public int Amount { get; set; }
    public DateTime ExpiresAt { get; set; }
    public CheckoutStatus Status { get; set; }
}
