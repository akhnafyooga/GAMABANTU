using GAMABANTU.Shared;

namespace GAMABANTU.Client.Services;

// Each interface maps to one area of the API. HttpBackend talks to it; LocalBackend is the demo without a server.
// Reads come from an in-memory cache that the backend keeps current. Writes are async and answer false when nothing
// was saved; the backend has then already told the person why.

/// <summary>Raised after any data change so components can re-render.</summary>
public interface IAppEvents
{
    event Action? Changed;
}

/// <summary>Whether the website can reach its data.</summary>
public interface IConnection
{
    /// <summary>The first load is done.</summary>
    bool Ready { get; }
    bool Online { get; }
    Task RetryAsync();
}

/// <summary>/api/auth, /api/me</summary>
public interface IAccountService
{
    UserAccount? User { get; }
    bool SignedIn { get; }

    /// <summary>For Google's own button. Null when Google isn't set up.</summary>
    string? GoogleClientId { get; }
    /// <summary>Sign in without Google. Only in the test version.</summary>
    bool TestSignIn { get; }
    /// <summary>For trying the app: no card check, arrival code, required proof or limits.</summary>
    bool TestMode { get; }
    /// <summary>Signed in, and done with the first steps. Test mode lets people skip those.</summary>
    /// <summary>First name of the other demo person. Null outside the demo.</summary>
    string? DemoOther { get; }
    Task<bool> StartDemoAsync();
    Task<bool> SwitchDemoAsync();
    bool IsSetUp => User is { } user && (user.Onboarded || TestMode);
    Task<bool> SignInWithGoogleAsync(string idToken);
    Task<bool> SignInWithUgmAsync();
    Task<bool> SignInAsync(string name, string email);
    /// <summary>Remembers the setup screen, so someone who leaves continues there.</summary>
    Task GoToSetupAsync(int step);
    Task<bool> SaveAboutAsync(StartMode mode, IReadOnlyCollection<Category> jobs, IReadOnlyCollection<string> areas);
    Task<bool> CompleteOnboardingAsync();
    /// <summary>Checks the card, or hands it to support. The form must have no <see cref="StudentCards.Problem"/>.</summary>
    Task<CardState> SendCardAsync(CardForm form);
    Task<bool> UpdateProfileAsync(string name, StartMode mode, NotificationPrefs prefs);
    Task<bool> SavePayoutAccountAsync(PayoutAccount account);
    Task<bool> SignOutAsync();
    /// <summary>Null when it worked, or a sentence that says why not.</summary>
    Task<string?> DeleteAccountAsync();
}

/// <summary>/api/tasks, /api/people</summary>
public interface IMarketplaceService
{
    /// <summary>My id. Never the id of a task's requester or Tasker when nobody is signed in.</summary>
    string Me { get; }

    /// <summary>Gets one task or person that isn't in the lists yet, such as from a link. Ask again after it.</summary>
    Task EnsureAsync(int? task = null, string? person = null);

    TaskItem? Find(int id);
    Person PersonOf(string? id);
    bool Knows(string personId);
    /// <summary>People I blocked, oldest first.</summary>
    IReadOnlyList<string> Blocked { get; }
    Task<bool> BlockAsync(string personId, bool block);
    IEnumerable<TaskItem> MyRequests { get; }
    IEnumerable<TaskItem> MyJobs { get; }
    IEnumerable<TaskItem> OpenJobs { get; }
    IEnumerable<Review> ReviewsOf(string personId);
    RatingSummary RatingOf(string personId);
    Review? MyReviewFor(int taskId);
    /// <summary>The place of my last posted task, offered again for the next one.</summary>
    Place? LastPlace { get; }

    /// <summary>Null when it wasn't posted.</summary>
    Task<TaskItem?> PostTaskAsync(TaskDraft draft);
    Task<bool> UpdateTaskAsync(int id, TaskDraft draft);
    Task<ClaimResult> ClaimAsync(int id);
    /// <summary>Every other step of the flow. Null when it worked, or a sentence that says why not.</summary>
    Task<string?> ActAsync(int id, FlowAction action, FlowInput? input = null);
    Task<bool> ReviewAsync(int taskId, int stars, string comment);
}

public enum ClaimResult { Claimed, Taken, NotAvailable, TooMany, LeftBefore, NeedsCard, Failed }

/// <summary>/api/tasks/{id}/messages. One chat per task and Tasker.</summary>
public interface IChatService
{
    /// <summary>The messages loaded so far. Empty until <see cref="RefreshAsync"/> got them.</summary>
    IReadOnlyList<ChatMessage> Thread(int taskId);
    /// <summary>Gets the newest messages. The chat page calls this every few seconds while it is open.</summary>
    Task RefreshAsync(int taskId);
    int CountIn(int taskId);
    int UnreadIn(int taskId);
    Task<bool> SendAsync(int taskId, string text, string? photo = null);
    Task MarkThreadReadAsync(int taskId);
}

/// <summary>/api/payments (Midtrans). The webhook moves the task to In progress.</summary>
public interface IPaymentService
{
    /// <summary>True while payments are pretend: the person confirms them here or by scanning the code.</summary>
    bool IsMock { get; }
    /// <summary>The payment behind a scanned code. Null when it doesn't exist.</summary>
    Task<MockPayment?> FindMockAsync(string id);
    /// <summary>Null when it worked, or a sentence that says why not.</summary>
    Task<string?> ConfirmMockAsync(string id);
    /// <summary>Null when the task can't be paid any more.</summary>
    Task<CheckoutSession?> StartCheckoutAsync(int taskId, PayMethod method, string? bank);
    CheckoutSession? Session(string id);
    /// <summary>The code that is still open, so closing the window doesn't lose it.</summary>
    CheckoutSession? OpenSession(int taskId);
    /// <summary>Asks if the payment arrived. The session changes when it did.</summary>
    Task CheckCheckoutAsync(string id);
    /// <summary>False when the payment can't be stopped, because it was just paid or the payment company is down.</summary>
    Task<bool> StopCheckoutAsync(string id);
    /// <summary>Refunds that wait for my bank account.</summary>
    IReadOnlyList<Refund> RefundsWithoutAccount { get; }
    /// <summary>The receipt of a refund that support sent by hand.</summary>
    string? ReceiptFor(int taskId);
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

/// <summary>/api/support. Only for people on the support list; the demo without a server has nobody in support.</summary>
public interface ISupportService
{
    /// <summary>How much is waiting. Null when I'm not in support.</summary>
    int? Waiting { get; }
    /// <summary>Null when the API didn't answer.</summary>
    Task<SupportInbox?> InboxAsync();
    /// <summary>Null when it isn't waiting any more.</summary>
    Task<SupportCase?> CaseAsync(int taskId);
    /// <summary>Like the next two: null when it worked, or a sentence that says why not.</summary>
    Task<string?> DecideAsync(int taskId, FlowAction action, string note);
    Task<string?> DecideCardAsync(string userId, bool ok, string reason);
    Task<string?> RefundSentAsync(int refundId, string receipt);
    Task<bool> MarkReportReadAsync(int taskId);
}

/// <summary>
/// Plays what a test can't wait for: the payment company, support and the clocks, and in the demo without a server also the
/// other student. Never on in production.
/// </summary>
public interface ISandbox
{
    bool Enabled { get; }
    Task<bool> SettleCheckoutAsync(string sessionId);
    Task SimulateReplyAsync(int taskId);
    /// <summary>What the other person, support or the clock could do with my task right now.</summary>
    IReadOnlyList<SandboxMove> MovesFor(int taskId);
    /// <summary>What support could decide about my student card.</summary>
    IReadOnlyList<SandboxMove> CardMoves { get; }
    bool CanReset { get; }
    Task ResetAsync();
}

public sealed record SandboxMove(string Label, Func<Task> Run);
