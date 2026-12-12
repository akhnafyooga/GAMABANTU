namespace GAMABANTU.Shared;

public enum Category { Cleaning, Pets, Delivery, Tutoring, Custom }

/// <summary>Task lifecycle: Open → Awaiting payment → In progress → Completed (or Cancelled).</summary>
public enum JobStatus { Open, AwaitingPayment, InProgress, Completed, Cancelled }

public enum StartMode { Requester, Tasker, Both }

public enum PayMethod { Qris, VirtualAccount }

public enum CheckoutStatus { Pending, Paid, Expired }

public sealed class Person
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Faculty { get; set; } = "UGM student";
    public int TasksDone { get; set; }
    public string WhatsApp { get; set; } = "";
    public DateTime JoinedAt { get; set; }

    public string Initials => Names.Initials(Name);
    public string FirstName => Names.First(Name);
}

public sealed class UserAccount
{
    /// <summary>The id other records use for this person (RequesterId, TaskerId, review FromId/ToId).</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string WhatsApp { get; set; } = "";
    public string Faculty { get; set; } = "UGM student";
    public StartMode Mode { get; set; } = StartMode.Both;
    public bool Onboarded { get; set; }
    public DateTime JoinedAt { get; set; }
    public NotificationPrefs Prefs { get; set; } = new();
    public PayoutAccount? Payout { get; set; }

    public string Initials => Names.Initials(Name);
    public string FirstName => Names.First(Name);
}

public sealed class NotificationPrefs
{
    public bool Payments { get; set; } = true;
    public bool Claims { get; set; } = true;
    public bool Payouts { get; set; } = true;
    public bool NearbyJobs { get; set; }
}

/// <summary>Where withdrawn earnings are sent.</summary>
public sealed class PayoutAccount
{
    public string Bank { get; set; } = "";
    public string AccountNumber { get; set; } = "";
    public string AccountName { get; set; } = "";

    public string Masked => AccountNumber.Length > 4 ? $"•••• {AccountNumber[^4..]}" : AccountNumber;
}

public sealed class TaskItem
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Details { get; set; } = "";
    public Category Category { get; set; }
    /// <summary>Area name. Everyone sees it.</summary>
    public string Location { get; set; } = "";
    /// <summary>The exact place. The API must leave it out unless PlaceRules.CanSeeExact allows it.</summary>
    public Place? Place { get; set; }
    public int Price { get; set; }
    public JobStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    public string RequesterId { get; set; } = "";
    public string? TaskerId { get; set; }

    public PayMethod? PaidWith { get; set; }
    public List<string> ProofPhotos { get; set; } = [];
    public string ProofNote { get; set; } = "";
    public bool ProofSubmitted { get; set; }

    /// <summary>Sandbox only: another Tasker wins the race when this one is claimed.</summary>
    public bool LosesClaimRace { get; set; }
    public string? CancelReason { get; set; }
    public bool ProblemReported { get; set; }
}

/// <summary>A rating left after a completed task. Requesters rate Taskers and Taskers rate requesters.</summary>
public sealed class Review
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public string FromId { get; set; } = "";
    public string ToId { get; set; } = "";
    public int Stars { get; set; }
    public string Comment { get; set; } = "";
    public DateTime At { get; set; }
}

/// <summary>An escrow payment attempt (Midtrans Snap/Core API transaction in production).</summary>
public sealed class CheckoutSession
{
    public string Id { get; set; } = "";
    public int TaskId { get; set; }
    public PayMethod Method { get; set; }
    public string? Bank { get; set; }
    public string? VaNumber { get; set; }
    public int Amount { get; set; }
    public DateTime ExpiresAt { get; set; }
    public CheckoutStatus Status { get; set; }
}

public sealed class ProblemReport
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public string Reason { get; set; } = "";
    public string Details { get; set; } = "";
    public DateTime At { get; set; }
}

public sealed class Notice
{
    public int Id { get; set; }
    public string Text { get; set; } = "";
    public string Href { get; set; } = "";
    public NoticeKind Kind { get; set; } = NoticeKind.Info;
    public DateTime At { get; set; }
    public bool Read { get; set; }
}

public enum NoticeKind { Info, Payment, Claim, Proof, Payout, Review, Support }

public sealed class Payout
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public int Amount { get; set; }
    public DateTime At { get; set; }
    public bool Withdrawn { get; set; }
}

public sealed record CategoryInfo(Category Key, string Name, string Blurb, string Icon, string Tint, int FromPrice);

/// <summary>Rating summary shown next to a person.</summary>
public sealed record RatingSummary(double Average, int Count)
{
    public string Label => Count == 0 ? "New" : Average.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
}

internal static class Names
{
    public static string Initials(string name) =>
        string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => p[0])).ToUpperInvariant();

    public static string First(string name) => name.Split(' ')[0];
}
