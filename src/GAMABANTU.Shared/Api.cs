namespace GAMABANTU.Shared;

// Response shapes returned by GAMABANTU.Api in addition to the domain models.

public sealed record ReviewView(int Stars, string Comment, DateTime At, string FromId, string FromName);

public sealed record PersonProfile(Person Person, RatingSummary Rating, IReadOnlyList<ReviewView> Reviews);

/// <summary>POST /api/auth/ugm. The ID token from Google Identity Services.</summary>
public sealed record UgmSignInRequest(string IdToken);

/// <summary>POST /api/auth/dev. Development only.</summary>
public sealed record DevSignInRequest(string Name, string Email);

/// <summary>PUT /api/me</summary>
public sealed record ProfileRequest(string Name, StartMode Mode, NotificationPrefs? Prefs);

/// <summary>PUT /api/me/about. Empty lists mean everything.</summary>
public sealed record AboutRequest(StartMode Mode, IReadOnlyList<Category>? Jobs, IReadOnlyList<string>? Areas);

/// <summary>PUT /api/me/setup. The setup screen to continue on, or done.</summary>
public sealed record SetupRequest(int Step, bool Done = false);

/// <summary>POST /api/dev/card. Test tools only.</summary>
public sealed record CardDecision(bool Ok);

/// <summary>POST /api/tasks/{id}/actions. Every step of the flow except claiming and paying.</summary>
public sealed record ActionRequest(FlowAction Action, FlowInput? Input = null);

/// <summary>POST /api/tasks/{id}/checkout</summary>
public sealed record CheckoutRequest(PayMethod Method, string? Bank);

/// <summary>
/// GET /api/updates. Everything the website shows to one person, so every page agrees and a check for news is one call.
/// Visitors get the open tasks without names or photos. SupportWaiting is null for everyone who isn't in support.
/// </summary>
public sealed record AppState(
    UserAccount? User, List<TaskItem> Tasks, List<Person> People, List<Review> Reviews, List<Notice> Notices,
    List<Payout> Payouts, List<Refund> Refunds, List<CheckoutSession> Checkouts, List<ChatSummary> Chats, Place? LastPlace, bool TestTools, int? SupportWaiting = null, string? GoogleClientId = null,
    List<string>? Blocked = null, bool MockPayments = false, bool TestMode = false,
    string? DemoOther = null);

/// <summary>GET /api/pay/{id}. What someone sees after scanning the code of a mock payment. They don't need to be signed in.</summary>
public sealed record MockPayment(string Id, string Title, int Amount, DateTime ExpiresAt, CheckoutStatus Status);

/// <summary>How many messages the chat of a task has, and how many are new for me. The messages load when the chat opens.</summary>
public sealed record ChatSummary(int TaskId, int Count, int Unread);

/// <summary>POST /api/tasks/{id}/messages</summary>
public sealed record MessageRequest(string Text, string? Photo = null);

/// <summary>Answer of POST /api/earnings/withdraw</summary>
public sealed record WithdrawReply(int Amount);

/// <summary>POST /api/tasks and PUT /api/tasks/{id}.</summary>
public sealed record TaskDraft(string Title, string Details, Category Category, string Location, int Price, Place? Place = null, DateOnly? NeededBy = null, IReadOnlyList<string>? Photos = null);

/// <summary>POST /api/tasks/{id}/reviews</summary>
public sealed record ReviewRequest(int Stars, string? Comment);

/// <summary>Limits the API enforces on task input. The client forms use the same numbers.</summary>
public static class TaskLimits
{
    public const int TitleMin = 5, TitleMax = 70;
    public const int DetailsMin = 10, DetailsMax = 500;
    public const int ReasonMax = 100;
    /// <summary>Photos per message in the flow: before, done, fix and report.</summary>
    public const int PhotosMax = 3;
    /// <summary>How long photos stay after the task ends.</summary>
    public static readonly TimeSpan PhotosKept = TimeSpan.FromDays(90);
    public const int PhotoBytesMax = 5 * 1024 * 1024;
    public const int ReviewCommentMax = 280;
    public const int ReportDetailsMin = 5, ReportDetailsMax = 500;
}

public static class TaskSort
{
    public const string Newest = "new";
    public const string HighestPay = "high";
    public const string LowestPay = "low";
}
