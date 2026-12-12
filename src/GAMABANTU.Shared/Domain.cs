namespace GAMABANTU.Shared;

public enum Category { Cleaning, Pets, Delivery, Tutoring, Custom }

/// <summary>Task lifecycle: Open → Awaiting payment → In progress → Checking → Completed, with On hold and Cancelled on the side. See <see cref="TaskFlow"/>.</summary>
public enum JobStatus { Open, AwaitingPayment, InProgress, Completed, Cancelled, Checking, OnHold }

/// <summary>Where the price of a task is right now.</summary>
public enum Money { None, Held, Paid, Refunded }

public enum RefundState { NeedsAccount, OnItsWay, Sent }

public enum StartMode { Requester, Tasker, Both }

public enum PayMethod { Qris, VirtualAccount }

public enum CheckoutStatus { Pending, Paid, Expired }

public sealed class Person
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Faculty { get; set; } = "UGM student";
    /// <summary>The year they started, from a checked student card.</summary>
    public int? Year { get; set; }
    public bool CardChecked { get; set; }
    public int TasksDone { get; set; }
    public DateTime JoinedAt { get; set; }

    public string Initials => Names.Initials(Name);
    public string FirstName => Names.First(Name);

    /// <summary>One line that helps people decide. Never claims a check that wasn't done.</summary>
    public string TrustLine => string.Join(" · ", new[]
    {
        CardChecked ? "UGM card checked" : "UGM card not checked yet",
        CardChecked ? $"{Faculty} {Year}".Trim() : null,
        TasksDone == 0 ? "New here" : $"{TasksDone} task{(TasksDone == 1 ? "" : "s")} done",
    }.Where(x => x is not null));
}

public sealed class UserAccount
{
    /// <summary>The id other records use for this person (RequesterId, TaskerId, review FromId/ToId).</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Faculty { get; set; } = "UGM student";
    public StartMode Mode { get; set; } = StartMode.Both;
    public bool Onboarded { get; set; }
    /// <summary>The setup screen to continue on: 2 card, 3 about you, 4 how it works. Signing in is 1.</summary>
    public int SetupStep { get; set; } = 2;
    public StudentCard Card { get; set; } = new();
    /// <summary>The kinds of jobs and the areas a Tasker wants. Empty means all.</summary>
    public List<Category> Jobs { get; set; } = [];
    public List<string> Areas { get; set; } = [];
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

public class TaskItem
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
    public DateTime? PhotosDeletedAt { get; set; }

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

    // The flow. Only TaskFlow changes these.

    /// <summary>The last day the job can be done, in Jakarta time.</summary>
    public DateOnly? NeededBy { get; set; }
    /// <summary>"Before" photos from the requester. Everyone who can see the task sees them.</summary>
    public List<string> Photos { get; set; } = [];
    public Money Money { get; set; }
    public RefundState? Refund { get; set; }
    public DateTime? ClaimedAt { get; set; }
    /// <summary>Taskers who left or were replaced. They can't claim this task again.</summary>
    public List<string> PastTaskers { get; set; } = [];
    /// <summary>A payment code is open until then, so the task can't close before it.</summary>
    public DateTime? CheckoutUntil { get; set; }

    /// <summary>Four digits only the requester sees. The Tasker types them in when they meet.</summary>
    public string ArrivalCode { get; set; } = "";
    public DateTime? ArrivedAt { get; set; }
    public DateTime? NobodyHereAt { get; set; }
    public List<string> NobodyHerePhotos { get; set; } = [];

    public DateTime? DoneAt { get; set; }
    public DateTime? CancelAskedAt { get; set; }
    public DateTime? FixAskedAt { get; set; }
    /// <summary>A fix can be asked for once.</summary>
    public bool FixUsed { get; set; }
    public string FixMessage { get; set; } = "";
    public List<string> FixPhotos { get; set; } = [];
    public string FixedNote { get; set; } = "";
    public List<string> FixedPhotos { get; set; } = [];

    public DateTime? HeldAt { get; set; }
    public JobStatus? HeldFrom { get; set; }
    /// <summary>The person who reported the problem.</summary>
    public string? HeldBy { get; set; }
    public bool HeldAnswered { get; set; }
    /// <summary>Why support decided what it did. Both people see it.</summary>
    public string SupportNote { get; set; } = "";

    /// <summary>What finished or cancelled the task.</summary>
    public FlowAction? EndedWith { get; set; }
    public DateTime? RemindedAt { get; set; }
}

/// <summary>Money on its way back to the person who paid.</summary>
public class Refund
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public string Title { get; set; } = "";
    public int Amount { get; set; }
    public RefundState State { get; set; }
    public DateTime At { get; set; }
    /// <summary>Link to the transfer receipt, when support sent it by hand.</summary>
    public string? Receipt { get; set; }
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
    /// <summary>The Tasker this payment is for. If another one has the task by the time it arrives, it goes back.</summary>
    public string? TaskerId { get; set; }
    public PayMethod Method { get; set; }
    public string? Bank { get; set; }
    /// <summary>The number to pay to. For Mandiri this is the bill number, and they also ask for <see cref="BillerCode"/>.</summary>
    public string? VaNumber { get; set; }
    public string? BillerCode { get; set; }
    /// <summary>Image of the QRIS code, when the payment is at Midtrans.</summary>
    public string? QrUrl { get; set; }
    /// <summary>False for the test payment that needs no Midtrans.</summary>
    public bool ByMidtrans { get; set; }
    /// <summary>When we last asked Midtrans about it.</summary>
    public DateTime? CheckedAt { get; set; }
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
    public string FromId { get; set; } = "";
    /// <summary>Only the sender and support see these.</summary>
    public List<string> Photos { get; set; } = [];
    public DateTime At { get; set; }
}

public class Notice
{
    public int Id { get; set; }
    public string Text { get; set; } = "";
    public string Href { get; set; } = "";
    public NoticeKind Kind { get; set; } = NoticeKind.Info;
    public DateTime At { get; set; }
    public bool Read { get; set; }
}

public enum NoticeKind { Info, Payment, Claim, Proof, Payout, Review, Support }

public class Payout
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
