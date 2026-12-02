using System.Text.RegularExpressions;

namespace GAMABANTU.Api.Storage;

/// <summary>Where proof-of-work photos are kept. Local disk today; swap for blob storage in production.</summary>
public interface IProofStore
{
    /// <summary>Saves the image and returns its file name.</summary>
    Task<string> SaveAsync(int taskId, byte[] image, string extension, CancellationToken ct);

    /// <summary>Null when the file doesn't exist or the name isn't one this store created.</summary>
    Stream? Open(int taskId, string fileName);
}

public sealed partial class FileProofStore(IConfiguration config, IHostEnvironment env) : IProofStore
{
    private readonly string root = Path.GetFullPath(config["Storage:ProofsPath"] is { Length: > 0 } p ? p : Path.Combine(env.ContentRootPath, "proofs"));

    public async Task<string> SaveAsync(int taskId, byte[] image, string extension, CancellationToken ct)
    {
        var dir = Path.Combine(root, taskId.ToString());
        Directory.CreateDirectory(dir);
        var name = $"{Guid.NewGuid():N}.{extension}";
        await File.WriteAllBytesAsync(Path.Combine(dir, name), image, ct);
        return name;
    }

    public Stream? Open(int taskId, string fileName)
    {
        if (!FileName().IsMatch(fileName)) return null;
        var path = Path.Combine(root, taskId.ToString(), fileName);
        return File.Exists(path) ? File.OpenRead(path) : null;
    }

    [GeneratedRegex(@"^[0-9a-f]{32}\.(jpg|png|webp)$")]
    private static partial Regex FileName();
}

/// <summary>Recognises an image by its first bytes rather than trusting the upload's content type.</summary>
public static class ImageKind
{
    public static (string Extension, string ContentType)? Detect(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return ("jpg", "image/jpeg");
        if (b.Length >= 8 && b[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return ("png", "image/png");
        if (b.Length >= 12 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8)) return ("webp", "image/webp");
        return null;
    }

    public static string ContentTypeOf(string fileName) => Path.GetExtension(fileName) switch
    {
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "image/jpeg",
    };
}
