namespace GAMABANTU.Shared;

// Response shapes returned by GAMABANTU.Api in addition to the domain models.

public sealed record ReviewView(int Stars, string Comment, DateTime At, string FromId, string FromName);

public sealed record PersonProfile(Person Person, RatingSummary Rating, IReadOnlyList<ReviewView> Reviews);

/// <summary>POST /api/auth/ugm. The ID token from Google Identity Services.</summary>
public sealed record UgmSignInRequest(string IdToken);

/// <summary>POST /api/auth/dev. Development only.</summary>
public sealed record DevSignInRequest(string Name, string Email);

/// <summary>PUT /api/me/onboarding. WhatsApp is the number after +62.</summary>
public sealed record OnboardingRequest(string WhatsApp, StartMode Mode);

/// <summary>PUT /api/me</summary>
public sealed record ProfileRequest(string Name, string WhatsApp, StartMode Mode, NotificationPrefs? Prefs);

/// <summary>POST /api/tasks and PUT /api/tasks/{id}.</summary>
public sealed record TaskDraft(string Title, string Details, Category Category, string Location, int Price, Place? Place = null, DateOnly? NeededBy = null, IReadOnlyList<string>? Photos = null);

/// <summary>POST /api/tasks/{id}/cancel and /release.</summary>
public sealed record ReasonRequest(string Reason);

/// <summary>POST /api/tasks/{id}/reviews</summary>
public sealed record ReviewRequest(int Stars, string? Comment);

/// <summary>POST /api/tasks/{id}/reports</summary>
public sealed record ReportRequest(string Reason, string Details);

/// <summary>GET /api/tasks/{id}/contact. The other person on the task, once the contact rule allows it.</summary>
public sealed record ContactView(string PersonId, string Name, string WhatsApp);

/// <summary>Limits the API enforces on task input. The client forms use the same numbers.</summary>
public static class TaskLimits
{
    public const int TitleMin = 5, TitleMax = 70;
    public const int DetailsMin = 10, DetailsMax = 500;
    public const int ReasonMax = 100;
    public const int ProofNoteMax = 300;
    public const int ProofPhotosMax = 2;
    /// <summary>Photos per message in the flow: before, done, fix and report.</summary>
    public const int PhotosMax = 3;
    public const int ProofPhotoBytesMax = 5 * 1024 * 1024;
    public const int ReviewCommentMax = 280;
    public const int ReportDetailsMin = 5, ReportDetailsMax = 500;
}

public static class TaskSort
{
    public const string Newest = "new";
    public const string HighestPay = "high";
    public const string LowestPay = "low";
}
