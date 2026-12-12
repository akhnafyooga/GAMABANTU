using GAMABANTU.Shared;

namespace GAMABANTU.Client.Services;

public static class TaskPlaces
{
    /// <summary>The exact place, or null when the person who is signed in may not see it.</summary>
    public static Place? ExactPlaceOf(this IMarketplaceService _, TaskItem task) =>
        PlaceRules.CanSeeExact(task, IMarketplaceService.Me) ? task.Place : null;

    /// <summary>The middle of the public circle.</summary>
    public static GeoPoint? AreaOf(this IMarketplaceService _, TaskItem task) =>
        task.Place is null ? null : PlaceRules.Blur(task.Place.Point);
}
