namespace GAMABANTU.Api;

/// <summary>Local runs only: passes everything that isn't /api on to the website's dev server, so both share one address and one cookie.</summary>
public static class WebsiteProxy
{
    public static void MapWebsite(this WebApplication app, string address)
    {
        var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, MaxConnectionsPerServer = 16 }) { BaseAddress = new Uri(address) };
        app.MapFallback("{**path}", async (HttpContext http) =>
        {
            try
            {
                using var answer = await client.GetAsync(http.Request.Path + http.Request.QueryString, HttpCompletionOption.ResponseHeadersRead, http.RequestAborted);
                http.Response.StatusCode = (int)answer.StatusCode;
                http.Response.ContentType = answer.Content.Headers.ContentType?.ToString();
                http.Response.Headers.CacheControl = "no-cache";
                await answer.Content.CopyToAsync(http.Response.Body, http.RequestAborted);
            }
            catch (HttpRequestException)
            {
                http.Response.StatusCode = StatusCodes.Status502BadGateway;
                await http.Response.WriteAsync($"The website isn't running at {address}.");
            }
        });
    }
}
