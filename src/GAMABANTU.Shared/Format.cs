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

    public static string Month(DateTime at) => at.ToString("MMMM yyyy", CultureInfo.InvariantCulture);

    public static string StatusLabel(JobStatus s, bool taskerView = false) => s switch
    {
        JobStatus.Open => taskerView ? "Open" : "Waiting for a Tasker",
        JobStatus.AwaitingPayment => "Waiting for payment",
        JobStatus.InProgress => "In progress",
        JobStatus.Completed => "Done",
        _ => "Cancelled",
    };
}
