using System.Text.RegularExpressions;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Endpoints;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace GAMABANTU.Api.Storage;

/// <summary>Where photos are kept: private Supabase buckets when they are set up, otherwise a folder on this computer.</summary>
public interface IPhotoStore
{
    /// <summary>Saves the image and returns its file name.</summary>
    Task<string> SaveAsync(string folder, byte[] image, string extension, CancellationToken ct);

    /// <summary>Null when the file doesn't exist or the name isn't one this store created.</summary>
    Task<Stream?> OpenAsync(string folder, string fileName, CancellationToken ct);

    /// <summary>True when the file is gone, also when it already was.</summary>
    Task<bool> DeleteAsync(string folder, string fileName, CancellationToken ct);
}

public static partial class PhotoNames
{
    public static string New(string extension) => $"{Guid.NewGuid():N}.{extension}";
    public static bool IsOurs(string fileName) => FileName().IsMatch(fileName);

    [GeneratedRegex(@"^[0-9a-f]{32}\.(jpg|png|webp)\z")]
    private static partial Regex FileName();
}

public sealed class FilePhotoStore(IConfiguration config, IHostEnvironment env) : IPhotoStore
{
    private readonly string root = Path.GetFullPath(config["Storage:PhotosPath"] is { Length: > 0 } p ? p : Path.Combine(env.ContentRootPath, "photos"));

    public async Task<string> SaveAsync(string folder, byte[] image, string extension, CancellationToken ct)
    {
        var dir = Path.Combine(root, folder);
        Directory.CreateDirectory(dir);
        var name = PhotoNames.New(extension);
        await File.WriteAllBytesAsync(Path.Combine(dir, name), image, ct);
        return name;
    }

    public Task<Stream?> OpenAsync(string folder, string fileName, CancellationToken ct) =>
        Task.FromResult<Stream?>(PathOf(folder, fileName) is { } path && File.Exists(path) ? File.OpenRead(path) : null);

    public Task<bool> DeleteAsync(string folder, string fileName, CancellationToken ct)
    {
        if (PathOf(folder, fileName) is { } path && File.Exists(path)) File.Delete(path);
        return Task.FromResult(true);
    }

    private string? PathOf(string folder, string fileName) => PhotoNames.IsOurs(fileName) ? Path.Combine(root, folder, fileName) : null;
}

/// <summary>Photos arrive inside the request as "data:image/…" text and are kept as files. The task keeps their links.</summary>
public static partial class TaskPhotos
{
    public const string NotAPhoto = "Photos must be JPEG, PNG or WebP images of 5 MB or smaller.";

    /// <summary>The browser keeps the photo but asks us each time, so the next person on a shared laptop can't open it.</summary>
    private const string AskFirst = "private, no-cache";

    /// <summary>Sends a photo. Call it only after checking that this person may see it.</summary>
    public static async Task<IResult> ShowAsync(IPhotoStore store, string folder, string file, HttpResponse response, CancellationToken ct, bool keep = true)
    {
        response.Headers.CacheControl = keep ? AskFirst : "no-store";
        response.Headers.XContentTypeOptions = "nosniff";
        var tag = new EntityTagHeaderValue($"\"{file}\""); // A saved photo never changes, so a browser that has it doesn't need it again.
        if (keep && response.HttpContext.Request.GetTypedHeaders().IfNoneMatch.Any(t => t.Compare(tag, useStrongComparison: false)))
        {
            response.Headers.ETag = tag.ToString();
            return Results.StatusCode(StatusCodes.Status304NotModified);
        }
        return await store.OpenAsync(folder, file, ct) is { } stream
            ? Results.File(stream, ImageKind.ContentTypeOf(file), entityTag: keep ? tag : null)
            : Replies.NotFound("We can’t find this photo.");
    }

    public static string LinkTo(int taskId, string file) => $"/api/tasks/{taskId}/photos/{file}";
    public static string FileOf(string link) => link[(link.LastIndexOf('/') + 1)..];

    /// <summary>Saves new photos and keeps the ones the person already had on this or another task of theirs.</summary>
    public static async Task<(List<string> Links, string? Problem)> SaveAsync(IPhotoStore store, AppDbContext db, int taskId, string userId, IReadOnlyList<string>? photos, CancellationToken ct)
    {
        if (photos is null || photos.Count == 0) return ([], null);
        if (photos.Count > TaskLimits.PhotosMax) return ([], $"Add up to {TaskLimits.PhotosMax} photos.");

        // Check all of them before saving one.
        var images = new List<(string? Keep, byte[] Bytes, string Extension)>();
        foreach (var photo in photos)
        {
            if (Link().Match(photo) is { Success: true } link && int.TryParse(link.Groups[1].Value, out var fromId))
            {
                var from = await db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == fromId, ct);
                if (from?.RequesterId != userId || !from.Photos.Contains(photo)) return ([], NotAPhoto);
                if (fromId == taskId) { images.Add((photo, [], "")); continue; }
                using var copy = new MemoryStream();
                await using (var stream = await store.OpenAsync(link.Groups[1].Value, link.Groups[2].Value, ct))
                {
                    if (stream is null) continue;
                    await stream.CopyToAsync(copy, ct);
                }
                images.Add((null, copy.ToArray(), Path.GetExtension(link.Groups[2].Value)[1..]));
            }
            else if (Read(photo) is { } image) images.Add((null, image.Bytes, image.Extension));
            else return ([], NotAPhoto);
        }

        var links = new List<string>();
        foreach (var (keep, bytes, extension) in images)
            links.Add(keep ?? LinkTo(taskId, await store.SaveAsync(taskId.ToString(), bytes, extension, ct)));
        return (links, null);
    }

    /// <summary>The photo without anything hidden in it. Null when it isn't one.</summary>
    public static (byte[] Bytes, string Extension)? Read(string? photo)
    {
        var comma = photo?.IndexOf(";base64,", StringComparison.Ordinal) ?? -1;
        if (comma < 0 || !photo!.StartsWith("data:image/") || photo.Length > TaskLimits.PhotoBytesMax / 3 * 4 + 100) return null;
        var bytes = new byte[photo.Length];
        if (!Convert.TryFromBase64String(photo[(comma + 8)..], bytes, out var length)) return null;
        return ImageKind.Detect(bytes.AsSpan(0, length)) is { } extension && PhotoCleaner.Clean(bytes[..length], extension) is { } clean ? (clean, extension) : null;
    }

    [GeneratedRegex(@"^/api/tasks/(\d+)/photos/([0-9a-f]{32}\.\w+)\z")]
    private static partial Regex Link();
}

/// <summary>Recognises an image by its first bytes rather than trusting what the sender says.</summary>
public static class ImageKind
{
    public static string? Detect(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "jpg";
        if (b.Length >= 8 && b[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return "png";
        if (b.Length >= 12 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8)) return "webp";
        return null;
    }

    public static string ContentTypeOf(string fileName) => Path.GetExtension(fileName) switch
    {
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "image/jpeg",
    };
}
