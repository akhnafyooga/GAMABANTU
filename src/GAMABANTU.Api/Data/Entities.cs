using System.Text.Json.Serialization;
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
    public StartMode Mode { get; set; } = StartMode.Both;
    public bool Onboarded { get; set; }
    public int SetupStep { get; set; } = 2;
    public List<Category> Jobs { get; set; } = [];
    public List<string> Areas { get; set; } = [];
    public DateTime JoinedAt { get; set; }

    public bool NotifyPayments { get; set; } = true;
    public bool NotifyClaims { get; set; } = true;
    public bool NotifyPayouts { get; set; } = true;
    public bool NotifyNearbyJobs { get; set; }

    public string? PayoutBank { get; set; }
    public string? PayoutAccountNumber { get; set; }
    public string? PayoutAccountName { get; set; }

    public CardState CardState { get; set; }
    public CardKind CardKind { get; set; }
    public string CardName { get; set; } = "";
    public string CardNim { get; set; } = "";
    public string CardReason { get; set; } = "";
    public DateTime? CardSentAt { get; set; }
    public DateTime? CardCheckedAt { get; set; }
    /// <summary>File name. Only while support looks at it.</summary>
    public string? CardPhoto { get; set; }
    /// <summary>Set once the card is checked. Unique: one NIM, one account.</summary>
    public string? Nim { get; set; }
    /// <summary>The row stays without any personal data, because finished tasks and payments point to it.</summary>
    public DateTime? DeletedAt { get; set; }
}

/// <summary>Two people who don't want to meet. It works both ways, but only the one who blocked can see and undo it.</summary>
public sealed class BlockEntity
{
    public string ById { get; set; } = "";
    public string PersonId { get; set; } = "";
    public DateTime At { get; set; }
}

/// <summary>A task as <see cref="TaskFlow"/> knows it, plus what only the database needs.</summary>
public sealed class TaskEntity : TaskItem
{
    [JsonIgnore] public UserEntity? Requester { get; set; }
    [JsonIgnore] public UserEntity? Tasker { get; set; }
    /// <summary>Goes up with every save, so two people can't change the same task at the same moment.</summary>
    [JsonIgnore] public int Version { get; set; }
    /// <summary>When a clock or a reminder needs this task next.</summary>
    [JsonIgnore] public DateTime? DueAt { get; set; }

    /// <summary>When it was completed or cancelled. Photos are kept for a while after that.</summary>
    [JsonIgnore] public DateTime? EndedAt { get; set; }

    public TaskItem Copy() => (TaskItem)MemberwiseClone();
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

public sealed class NoticeEntity : Notice
{
    public string UserId { get; set; } = "";
}

public sealed class PayoutEntity : Payout
{
    public string UserId { get; set; } = "";
    public int? TaskId { get; set; }
    public int? WithdrawalId { get; set; }
}

/// <summary>Money a Tasker sent to their bank, with the account as it was then.</summary>
public sealed class WithdrawalEntity
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public int Amount { get; set; }
    public string Bank { get; set; } = "";
    public string AccountNumber { get; set; } = "";
    public string AccountName { get; set; } = "";
    public DateTime At { get; set; }
}

public sealed class RefundEntity : Refund
{
    public string UserId { get; set; } = "";
    /// <summary>The payment company can't send this one back, so support does it.</summary>
    public bool ByHand { get; set; }
    /// <summary>File name of the transfer receipt, and who in support sent it.</summary>
    public string? ReceiptFile { get; set; }
    public string? SentBy { get; set; }
    public DateTime? SentAt { get; set; }
    /// <summary>The payment this gives back. One payment is never refunded twice.</summary>
    public string? CheckoutId { get; set; }
    public int Tries { get; set; }
    public int Refusals { get; set; }
    public DateTime? NextTry { get; set; }
}

public sealed class ReportEntity
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public string ReporterId { get; set; } = "";
    public string Reason { get; set; } = "";
    public string Details { get; set; } = "";
    /// <summary>Only for support. No page shows them to the other person.</summary>
    public List<string> Photos { get; set; } = [];
    public DateTime At { get; set; }
    /// <summary>When support answered or the two people solved it.</summary>
    public DateTime? HandledAt { get; set; }
}

/// <summary>Who in support opened the photo of a student card, and when.</summary>
public sealed class CardViewEntity
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public string ViewerId { get; set; } = "";
    public DateTime At { get; set; }
}
