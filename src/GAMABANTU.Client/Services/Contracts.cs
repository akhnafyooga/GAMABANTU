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
    /// <summary>Remembers the setup screen, so someone who leaves continues there.</summary>
    Task GoToSetupAsync(int step);
    Task SaveAboutAsync(StartMode mode, IReadOnlyCollection<Category> jobs, IReadOnlyCollection<string> areas);
    Task CompleteOnboardingAsync();
    /// <summary>Checks the card, or hands it to support. The form must have no <see cref="StudentCards.Problem"/>.</summary>
    Task<CardState> SendCardAsync(CardForm form);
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
    /// <summary>The place of my last posted task, offered again for the next one.</summary>
    Place? LastPlace { get; }

    /// <summary>Null when the student card isn't checked yet.</summary>
    Task<TaskItem?> PostTaskAsync(TaskDraft draft);
    Task UpdateTaskAsync(int id, TaskDraft draft);
    Task<ClaimResult> ClaimAsync(int id);
    /// <summary>Every other step of the flow. Null when it worked, or a sentence that says why not.</summary>
    Task<string?> ActAsync(int id, FlowAction action, FlowInput? input = null);
    Task ReviewAsync(int taskId, int stars, string comment);
}

public enum ClaimResult { Claimed, Taken, NotAvailable, TooMany, LeftBefore, NeedsCard }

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
    /// <summary>Null when the task can't be paid any more.</summary>
    Task<CheckoutSession?> StartCheckoutAsync(int taskId, PayMethod method, string? bank);
    CheckoutSession? Session(string id);
    /// <summary>The code that is still open, so closing the window doesn't lose it.</summary>
    CheckoutSession? OpenSession(int taskId);
    Task StopCheckoutAsync(string id);
    /// <summary>Refunds that wait for my bank account.</summary>
    IReadOnlyList<Refund> RefundsWithoutAccount { get; }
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
    Task SettleCheckoutAsync(string sessionId);
    Task SimulateReplyAsync(int taskId);
    /// <summary>What the other person, support or the clock could do with my task right now.</summary>
    IReadOnlyList<SandboxMove> MovesFor(int taskId);
    /// <summary>What support could decide about my student card.</summary>
    IReadOnlyList<SandboxMove> CardMoves { get; }
    Task ResetAsync();
}

public sealed record SandboxMove(string Label, Func<Task> Run);
