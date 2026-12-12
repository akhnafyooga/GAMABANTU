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

    public static string Metres(double m) => m < 1000 ? $"{Math.Round(m / 10) * 10:0} m" : $"{(m / 1000).ToString("0.0", CultureInfo.InvariantCulture)} km";

    public static string Month(DateTime at) => at.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
}
