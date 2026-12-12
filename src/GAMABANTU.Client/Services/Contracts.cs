using GAMABANTU.Shared;

namespace GAMABANTU.Client.Services;

// Each interface maps to one area of the planned REST API (see docs/02-architecture.md).
// Reads come from an in-memory cache that the backend keeps current; writes are async
// so an HTTP implementation can replace the local sandbox without touching pages.

/// <summary>Raised after any data change so components can re-render.</summary>
public interface IAppEvents
{
    event Action? Changed;
}

/// <summary>/api/auth, /api/me</summary>
public interface IAccountService
{
    UserAccount? User { get; }
    bool SignedIn { get; }
    bool Ready { get; }

    Task SignInWithUgmAsync();
    Task SignInAsync(string name, string email);
    Task CompleteOnboardingAsync(StartMode mode);
    Task UpdateProfileAsync(string name, StartMode mode, NotificationPrefs prefs);
    Task SavePayoutAccountAsync(PayoutAccount account);
    Task SignOutAsync();
}

/// <summary>/api/tasks, /api/people</summary>
public interface IMarketplaceService
{
    const string Me = "me";

    TaskItem? Find(int id);
    Person PersonOf(string? id);
    IEnumerable<TaskItem> MyRequests { get; }
    IEnumerable<TaskItem> MyJobs { get; }
    IEnumerable<TaskItem> OpenJobs { get; }
    IEnumerable<Review> ReviewsOf(string personId);
    RatingSummary RatingOf(string personId);
    Review? MyReviewFor(int taskId);
    int HeldInEscrow { get; }
    /// <summary>The place of my last posted task, offered again for the next one.</summary>
    Place? LastPlace { get; }

    Task<TaskItem> PostTaskAsync(TaskDraft draft);
    Task UpdateTaskAsync(int id, TaskDraft draft);
    Task CancelAsync(int id, string reason);
    Task<ClaimResult> ClaimAsync(int id);
    Task ReleaseAsync(int id, string reason);
    Task SubmitProofAsync(int id, IReadOnlyList<string> photos, string note);
    Task ConfirmCompletionAsync(int id);
    Task ReviewAsync(int taskId, int stars, string comment);
    Task ReportProblemAsync(int taskId, string reason, string details);
}

public enum ClaimResult { Claimed, Taken, NotAvailable }

/// <summary>/api/tasks/{id}/messages. One chat per task and Tasker.</summary>
public interface IChatService
{
    IReadOnlyList<ChatMessage> Thread(int taskId);
    int UnreadIn(int taskId);
    Task<bool> SendAsync(int taskId, string text);
    Task MarkThreadReadAsync(int taskId);
}

/// <summary>/api/payments (Midtrans). The webhook moves the task to In progress.</summary>
public interface IPaymentService
{
    Task<CheckoutSession> StartCheckoutAsync(int taskId, PayMethod method, string? bank);
    CheckoutSession? Session(string id);
}

/// <summary>/api/notifications</summary>
public interface INotificationService
{
    IReadOnlyList<Notice> Notices { get; }
    int UnreadCount { get; }
    Task MarkReadAsync(int id);
    Task MarkAllReadAsync();
}

/// <summary>/api/earnings</summary>
public interface IEarningsService
{
    IReadOnlyList<Payout> Payouts { get; }
    int TotalEarned { get; }
    int NotWithdrawn { get; }
    Task<int> WithdrawAllAsync();
}

/// <summary>
/// Plays the other side of the marketplace until the API exists: other students claiming,
/// paying and confirming, and Midtrans settling a payment. Not part of the production contract.
/// </summary>
public interface ISandbox
{
    bool Enabled { get; }
    Task SimulateClaimAsync(int taskId);
    Task SettleCheckoutAsync(string sessionId);
    Task SimulateProofAsync(int taskId);
    Task SimulateReplyAsync(int taskId);
    Task SimulateRequesterPaidAsync(int taskId);
    Task SimulateRequesterConfirmedAsync(int taskId);
    Task ResetAsync();
}
