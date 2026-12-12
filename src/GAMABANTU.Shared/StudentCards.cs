using System.Text.RegularExpressions;

namespace GAMABANTU.Shared;

public enum CardState { None, Waiting, Checked, Refused }

/// <summary>What the person showed us. Only a student card can be checked by the app itself.</summary>
public enum CardKind { Student, Registration, Staff }

/// <summary>The card check of one account. Only the owner and support see it.</summary>
public sealed class StudentCard
{
    public CardState State { get; set; }
    public CardKind Kind { get; set; }
    public string Name { get; set; } = "";
    public string Nim { get; set; } = "";
    /// <summary>Kept only while support looks at it. Deleted as soon as there is an answer.</summary>
    public string? Photo { get; set; }
    /// <summary>Why support has to look, or why support said no.</summary>
    public string Reason { get; set; } = "";
    public DateTime? SentAt { get; set; }
    public DateTime? CheckedAt { get; set; }
}

/// <param name="ReadNim">The NIM the phone read from the photo, before any changes. Null when it couldn't read one.</param>
public sealed record CardForm(CardKind Kind, string Name, string Nim, string? Photo, string? ReadNim, bool Agreed);

public sealed record CardText(string? Name, string? Nim);

/// <summary>Reads, checks and decides about student cards. See docs/10, section 4.</summary>
public static partial class StudentCards
{
    public static readonly TimeSpan SupportTime = TimeSpan.FromDays(1);

    private static readonly Dictionary<string, string> Faculties = new()
    {
        ["BI"] = "Biologi", ["EK"] = "FEB", ["FA"] = "Farmasi", ["FI"] = "Filsafat", ["GE"] = "Geografi", ["HK"] = "Hukum", ["KG"] = "Kedokteran Gigi",
        ["KH"] = "Kedokteran Hewan", ["KT"] = "Kehutanan", ["KU"] = "FK-KMK", ["PA"] = "MIPA", ["PN"] = "Pertanian", ["PS"] = "Psikologi", ["PT"] = "Peternakan",
        ["SA"] = "Ilmu Budaya", ["SP"] = "FISIPOL", ["SV"] = "Sekolah Vokasi", ["TK"] = "Teknik", ["TP"] = "Teknologi Pertanian",
    };

    /// <summary>Posting and claiming need a checked card. Looking around doesn't.</summary>
    public static bool CanUse(UserAccount? user) => user?.Card.State == CardState.Checked;

    /// <summary>"23/512345/TK/56789" with or without spaces and small letters. Null when it isn't a NIM.</summary>
    public static string? CleanNim(string? nim) =>
        NimPattern().Match((nim ?? "").ToUpperInvariant()) is { Success: true } m && m.Value.Trim().Length == (nim ?? "").Trim().Length ? Format(m) : null;

    public static string? Faculty(string? nim) => CleanNim(nim) is { } n ? Faculties.GetValueOrDefault(n[10..12]) : null;

    public static int? Year(string? nim) => CleanNim(nim) is { } n ? 2000 + int.Parse(n[..2]) : null;

    /// <summary>What's missing in the form, or null when it can be sent.</summary>
    public static string? Problem(CardForm f, DateTime now)
    {
        if (f.Photo is null) return "Add a photo first.";
        if (f.Name.Trim().Length < 3) return "Write your full name.";
        if (f.Kind == CardKind.Student)
        {
            if (CleanNim(f.Nim) is null) return "Write your NIM like 23/512345/TK/56789.";
            if (Year(f.Nim) > now.Year) return "The first two numbers of the NIM are your starting year. Check them.";
        }
        return f.Agreed ? null : "Tick the box so we can check your card.";
    }

    /// <summary>Why support has to look at it. Null when everything matches and the app can say yes.</summary>
    public static string? NeedsSupport(CardForm f, string accountName, bool nimTaken)
    {
        if (f.Kind != CardKind.Student) return "Support checks this kind of proof.";
        if (nimTaken) return "Another account already uses this NIM.";
        if (Faculty(f.Nim) is null) return "We don’t know the faculty in this NIM.";
        if (!SameName(f.Name, accountName)) return "The name on the card is different from your account name.";
        return CleanNim(f.ReadNim) == CleanNim(f.Nim) ? null : "The app couldn’t read this NIM on the photo.";
    }

    /// <summary>True when the shorter name fits in the longer one. "M. Rizky" fits "Muhammad Rizky Pratama".</summary>
    public static bool SameName(string a, string b)
    {
        var (x, y) = (Words(a), Words(b));
        var (few, many) = x.Count <= y.Count ? (x, y) : (y, x);
        if (few.Count == 0 || !few.Any(w => w.Length > 1)) return false;
        foreach (var word in few)
        {
            var i = many.FindIndex(w => w == word || (word.Length == 1 || w.Length == 1) && w[0] == word[0]);
            if (i < 0) return false;
            many.RemoveAt(i);
        }
        return true;
    }

    /// <summary>Finds the name and NIM in the text the phone read from the photo.</summary>
    public static CardText Read(string? text, string accountName)
    {
        text ??= "";
        var nim = NimPattern().Match(text.ToUpperInvariant().Replace('|', '/').Replace('\\', '/')); // The reader mixes these up.
        var lines = text.Split('\n').Select(CleanLine).Where(l => l.Length > 2).ToList();
        var name = lines.FirstOrDefault(l => SameName(l, accountName) && l.Length >= 5)
            ?? lines.Where(l => l.Contains(' ') && !NotAName().IsMatch(l)).FirstOrDefault();
        return new(name, nim.Success ? Format(nim) : null);
    }

    private static string Format(Match m) => $"{m.Groups[1]}/{m.Groups[2]}/{m.Groups[3]}/{m.Groups[4]}";

    private static string CleanLine(string line)
    {
        var s = NameLabel().Replace(string.Join(' ', NotLetters().Replace(line, " ").Split(' ', StringSplitOptions.RemoveEmptyEntries)), "").Trim();
        return System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant());
    }

    private static List<string> Words(string name) => [.. NotLetters().Replace(name, " ").ToLowerInvariant().Split([' ', '.'], StringSplitOptions.RemoveEmptyEntries)];

    [GeneratedRegex(@"(?<!\d)(\d{2})\s*/\s*(\d{6})\s*/\s*([A-Z]{2})\s*/\s*(\d{5})(?!\d)")]
    private static partial Regex NimPattern();

    [GeneratedRegex(@"[^\p{L}.' ]+")]
    private static partial Regex NotLetters();

    [GeneratedRegex(@"^(nama|name)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NameLabel();

    [GeneratedRegex(@"universitas|gadjah|mada|mahasiswa|kartu|tanda|fakultas|sekolah|program|studi|bank|berlaku|student|university|card|prodi|yogyakarta", RegexOptions.IgnoreCase)]
    private static partial Regex NotAName();
}
