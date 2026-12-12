using System.Globalization;

namespace GAMABANTU.Shared;

public sealed record GeoPoint(double Lat, double Lng);

/// <summary>The exact place of a task. Private: show it only when <see cref="PlaceRules.CanSeeExact"/> says so.</summary>
public sealed record Place(double Lat, double Lng, string Area, string Address = "", string Note = "")
{
    public GeoPoint Point => new(Lat, Lng);
}

/// <summary>Where tasks can be, and who may see the exact spot.</summary>
public static class PlaceRules
{
    public static readonly GeoPoint Campus = new(-7.7680, 110.3770);

    /// <summary>The circle strangers see. It always contains the real pin.</summary>
    public const int AreaMetres = 300;
    public const int MaxFromCampusMetres = 25_000;

    /// <summary>Above this, the phone isn't sure where it is and the person should check the pin.</summary>
    public const int RoughMetres = 100;
    public const int AreaMax = 60, AddressMax = 160, NoteMax = 120;

    // 400 m squares. The middle of a square is at most 283 m from any point in it.
    private const double LatStep = 400 / 111_320d;
    private static readonly double LngStep = LatStep / Math.Cos(Campus.Lat * Math.PI / 180);

    /// <summary>
    /// The public spot for a place: the middle of a fixed square. It doesn't follow the real pin,
    /// and it is always the same, so nobody can work out the pin by looking many times.
    /// </summary>
    public static GeoPoint Blur(GeoPoint p) =>
        new(Math.Round((Math.Floor(p.Lat / LatStep) + 0.5) * LatStep, 6), Math.Round((Math.Floor(p.Lng / LngStep) + 0.5) * LngStep, 6));

    /// <summary>The requester always sees it. The Tasker sees it only between payment and done.</summary>
    public static bool CanSeeExact(TaskItem t, string personId) =>
        personId.Length > 0 && (t.RequesterId == personId || t.TaskerId == personId && t.Status is (JobStatus.InProgress or JobStatus.Checking));

    public static bool InRange(GeoPoint p) => Metres(p, Campus) <= MaxFromCampusMetres;

    public static double Metres(GeoPoint a, GeoPoint b)
    {
        static double Rad(double d) => d * Math.PI / 180;
        var h = Math.Pow(Math.Sin(Rad(b.Lat - a.Lat) / 2), 2)
            + Math.Cos(Rad(a.Lat)) * Math.Cos(Rad(b.Lat)) * Math.Pow(Math.Sin(Rad(b.Lng - a.Lng) / 2), 2);
        return 2 * 6_371_000 * Math.Asin(Math.Sqrt(h));
    }

    /// <summary>Rough on purpose: a job's place is only public to about 300 m.</summary>
    public static string Distance(double metres) =>
        metres < 500 ? "Less than 500 m away" : $"About {(metres / 1000).ToString("0.0", CultureInfo.InvariantCulture)} km away";

    /// <summary>Fits what a Tasker asked for during setup. Empty choices mean everything.</summary>
    /// <param name="near">The public spot of the job.</param>
    public static bool ForYou(TaskItem t, GeoPoint? near, IReadOnlyCollection<Category> jobs, IReadOnlyCollection<string> areas) =>
        (jobs.Count == 0 || jobs.Contains(t.Category)) &&
        (areas.Count == 0 || areas.Contains(t.Location) || near is { } p && Catalog.Spots.Any(s => areas.Contains(s.Name) && Metres(s.Point, p) <= 800));

    /// <summary>Area name when the address lookup doesn't give one: the nearest place we know.</summary>
    public static string NearestArea(GeoPoint p)
    {
        var near = Catalog.Spots.MinBy(s => Metres(s.Point, p))!;
        return Metres(near.Point, p) <= 1_200 ? near.Name : "Yogyakarta";
    }
}
