using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using GAMABANTU.Api.Auth;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace GAMABANTU.Api.Tests;

/// <summary>Runs the real API against a fresh in-memory SQLite database seeded with the demo marketplace.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Database:InMemory", "true");
        builder.UseSetting("Database:Seed", "true");
        builder.UseSetting("Auth:DevSignIn", "true");
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<IGoogleIdTokenValidator>(Google);
            s.AddDataProtection().UseEphemeralDataProtectionProvider();
        });
    }

    public FakeGoogle Google { get; } = new();
}

/// <summary>Stands in for Google: a token is valid only if a test registered it.</summary>
public sealed class FakeGoogle : IGoogleIdTokenValidator
{
    private readonly Dictionary<string, GoogleIdentity> tokens = [];

    public string Issue(string email, bool verified = true, string? name = null, string? subject = null)
    {
        var token = $"token-{Guid.NewGuid():N}";
        lock (tokens) tokens[token] = new GoogleIdentity(subject ?? $"sub-{email}", email, verified, name);
        return token;
    }

    public Task<GoogleIdentity?> ValidateAsync(string? idToken, CancellationToken ct)
    {
        lock (tokens) return Task.FromResult(idToken is not null && tokens.TryGetValue(idToken, out var id) ? id : null);
    }
}

public static class HttpExtensions
{
    public static async Task<T> GetJsonAsync<T>(this HttpClient client, string url) =>
        (await client.GetFromJsonAsync<T>(url, ApiFactory.Json))!;

    public static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PostAsJsonAsync(url, body, ApiFactory.Json);

    public static Task<HttpResponseMessage> PutJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PutAsJsonAsync(url, body, ApiFactory.Json);

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(ApiFactory.Json))!;
}
