using System.Globalization;

namespace GAMABANTU.Shared;

public static class Fmt
{
    public static string Rp(int amount) => "Rp " + amount.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '.');

    public static string Ago(DateTime at)
    {
        var d = DateTime.Now - at;
        if (d.TotalMinutes < 1) return "just now";
        if (d.TotalMinutes < 60) return $"{(int)d.TotalMinutes} min ago";
        if (d.TotalHours < 24) return $"{(int)d.TotalHours} h ago";
        if (d.TotalDays < 2) return "yesterday";
        return Date(at);
    }

    public static string Date(DateTime at) => at.ToString("ddd, d MMM", CultureInfo.InvariantCulture);

    /// <summary>A deadline to read after "by": "14.30 tomorrow" or "the end of Tuesday".</summary>
    public static string By(DateTime at, DateTime now)
    {
        (at, now) = (at.ToLocalTime(), now.ToLocalTime());
        var endOfDay = at.TimeOfDay == TimeSpan.Zero;
        var day = endOfDay ? at.AddDays(-1).Date : at.Date;
        var name = (day - now.Date).Days switch
        {
            <= 0 => "today",
            1 => "tomorrow",
            < 7 => day.ToString("dddd", CultureInfo.InvariantCulture),
            _ => Date(day),
        };
        if (endOfDay) return $"the end of {name}";
        var time = at.ToString("HH.mm", CultureInfo.InvariantCulture);
        return name is "today" or "tomorrow" ? $"{time} {name}" : $"{time} on {name}";
    }

    public static string Date(DateOnly day) => Date(day.ToDateTime(TimeOnly.MinValue));

    public static string Metres(double m) => m < 1000 ? $"{Math.Round(m / 10) * 10:0} m" : $"{(m / 1000).ToString("0.0", CultureInfo.InvariantCulture)} km";

    public static string Month(DateTime at) => at.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
}
