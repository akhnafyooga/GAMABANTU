using System.Net;
using System.Net.Http.Headers;

namespace GAMABANTU.Api.Storage;

/// <summary>Thrown when the place where photos are kept doesn't answer. The person reads <see cref="Sorry"/>.</summary>
public sealed class PhotoStoreException(string message, Exception? inner = null) : Exception(message, inner)
{
    public const string Sorry = "We can’t reach our photo storage right now. Try again in a minute, or go on without a photo if you can.";
}

/// <summary>
/// Photos in two private Supabase buckets: student cards apart from everything else. Only the API holds the key,
/// so a photo can't be opened without passing the API's own checks.
/// </summary>
public sealed class SupabasePhotoStore(HttpClient http, ILogger<SupabasePhotoStore> log) : IPhotoStore
{
    public const string CardsFolder = "cards", CardsBucket = "student-cards", PhotosBucket = "proofs";
    private const int DeleteTries = 3;

    public static void Configure(HttpClient http, string url, string key)
    {
        http.BaseAddress = new Uri(url.TrimEnd('/') + "/storage/v1/object/");
        http.Timeout = TimeSpan.FromSeconds(20);
        // Supabase wants the same key in both places, for the old and the new kind of key.
        http.DefaultRequestHeaders.Add("apikey", key);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }

    public async Task<string> SaveAsync(string folder, byte[] image, string extension, CancellationToken ct)
    {
        var name = PhotoNames.New(extension);
        using var request = new HttpRequestMessage(HttpMethod.Post, PathOf(folder, name)) { Content = new ByteArrayContent(image) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(ImageKind.ContentTypeOf(name));
        using var response = await SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) throw await FailedAsync("save", response, ct);
        return name;
    }

    public async Task<Stream?> OpenAsync(string folder, string fileName, CancellationToken ct)
    {
        if (!PhotoNames.IsOurs(fileName)) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, PathOf(folder, fileName));
        using var response = await SendAsync(request, ct);
        if (response.IsSuccessStatusCode) return new MemoryStream(await response.Content.ReadAsByteArrayAsync(ct));
        return await IsMissingAsync(response, ct) ? null : throw await FailedAsync("open", response, ct);
    }

    /// <summary>The decision this belongs to is already saved, so a failure is logged instead of shown.</summary>
    public async Task<bool> DeleteAsync(string folder, string fileName, CancellationToken ct)
    {
        if (!PhotoNames.IsOurs(fileName)) return true;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Delete, PathOf(folder, fileName));
                using var response = await SendAsync(request, ct);
                if (response.IsSuccessStatusCode || await IsMissingAsync(response, ct)) return true;
                throw await FailedAsync("delete", response, ct);
            }
            catch (PhotoStoreException e) when (attempt == DeleteTries)
            {
                log.LogError(e, "Delete this photo by hand: {Path}", PathOf(folder, fileName));
                return false;
            }
            catch (PhotoStoreException)
            {
                await Task.Delay(200 * attempt, ct);
            }
        }
    }

    private static string PathOf(string folder, string fileName) => $"{(folder == CardsFolder ? CardsBucket : PhotosBucket)}/{folder}/{fileName}";

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            return await http.SendAsync(request, ct);
        }
        catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new PhotoStoreException("Supabase storage didn't answer.", e);
        }
    }

    /// <summary>Supabase may answer 400 for a file that isn't there, and says why in the text.</summary>
    private static async Task<bool> IsMissingAsync(HttpResponseMessage response, CancellationToken ct) =>
        response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest
        && (await response.Content.ReadAsStringAsync(ct)).Contains("Object not found", StringComparison.OrdinalIgnoreCase);

    private static async Task<PhotoStoreException> FailedAsync(string what, HttpResponseMessage response, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct);
        return new($"Supabase storage couldn't {what} a photo: {(int)response.StatusCode} {text[..Math.Min(text.Length, 300)]}");
    }
}
