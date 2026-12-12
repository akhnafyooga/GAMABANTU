using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace GAMABANTU.Client.Services;

/// <summary>Turns a chosen file into the small JPEG text we keep and send.</summary>
public static class PhotoReader
{
    public static async Task<(string? Photo, string? Error)> ReadAsync(IBrowserFile file)
    {
        if (!file.ContentType.StartsWith("image/")) return (null, "That isn’t a photo. Use a JPG or PNG.");
        try
        {
            // Made smaller before it is kept. The browser never answers for a format it can't read, so don't wait forever.
            var resized = await file.RequestImageFileAsync("image/jpeg", 900, 900).AsTask().WaitAsync(TimeSpan.FromSeconds(10));
            await using var stream = resized.OpenReadStream(maxAllowedSize: 3 * 1024 * 1024);
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            return ($"data:image/jpeg;base64,{Convert.ToBase64String(ms.ToArray())}", null);
        }
        catch (Exception ex) when (ex is TimeoutException or JSException or IOException)
        {
            return (null, "We can’t open that photo. Use a JPG or PNG.");
        }
    }
}
