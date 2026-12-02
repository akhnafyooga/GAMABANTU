namespace GAMABANTU.Shared;

// Response shapes returned by GAMABANTU.Api in addition to the domain models.

public sealed record ReviewView(int Stars, string Comment, DateTime At, string FromId, string FromName);

public sealed record PersonProfile(Person Person, RatingSummary Rating, IReadOnlyList<ReviewView> Reviews);

public static class TaskSort
{
    public const string Newest = "new";
    public const string HighestPay = "high";
    public const string LowestPay = "low";
}
