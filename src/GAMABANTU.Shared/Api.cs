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

public static class TaskSort
{
    public const string Newest = "new";
    public const string HighestPay = "high";
    public const string LowestPay = "low";
}
