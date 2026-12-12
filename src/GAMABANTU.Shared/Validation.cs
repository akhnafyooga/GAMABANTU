using System.Globalization;
using System.Text.RegularExpressions;

namespace GAMABANTU.Shared;

public static partial class Validation
{
    public static string? UgmEmail(string? email)
    {
        var e = email?.Trim() ?? "";
        if (!EmailPattern().IsMatch(e)) return "Enter a valid email address.";
        return IsUgmAddress(e) ? null : "Use your UGM email (ending in ugm.ac.id).";
    }

    /// <summary>Exact UGM domains only, so look-alikes such as x@notugm.ac.id are rejected.</summary>
    public static bool IsUgmAddress(string? email)
    {
        var at = email?.Trim().LastIndexOf('@') ?? -1;
        if (at <= 0) return false;
        var domain = email!.Trim()[(at + 1)..];
        return UgmDomains.Any(d => domain.Equals(d, StringComparison.OrdinalIgnoreCase));
    }

    public static readonly string[] UgmDomains = ["mail.ugm.ac.id", "ugm.ac.id"];

    public static string? Password(string? password) =>
        (password?.Length ?? 0) >= 8 ? null : "Password must be at least 8 characters.";

    /// <summary>Indonesian bank account numbers are 10–16 digits.</summary>
    public static string? BankAccount(string? number)
    {
        var digits = new string((number ?? "").Where(char.IsDigit).ToArray());
        return digits.Length is >= 10 and <= 16 ? null : "Enter 10 to 16 digits.";
    }

    public static string NameFromEmail(string email)
    {
        var local = email.Trim().Split('@')[0].Replace('_', '.');
        var parts = local.Split('.', StringSplitOptions.RemoveEmptyEntries).Select(p => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(p));
        return string.Join(' ', parts);
    }

    /// <summary>Only allow app-relative return URLs, never another site.</summary>
    public static string? SafeReturnUrl(string? url) =>
        string.IsNullOrWhiteSpace(url) || url.Contains("//") || url.Contains(':') || url.StartsWith("login") || url.StartsWith("signup") || url.StartsWith("onboarding")
            ? null
            : url.TrimStart('/');

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();
}
