using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Shared;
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
        builder.UseSetting("Storage:ProofsPath", ProofsPath);
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<IGoogleIdTokenValidator>(Google);
            s.AddDataProtection().UseEphemeralDataProtectionProvider();
        });
    }

    public FakeGoogle Google { get; } = new();

    public string ProofsPath { get; } = Path.Combine(Path.GetTempPath(), $"gamabantu-proofs-{Guid.NewGuid():N}");

    /// <summary>Signs in a seeded or new user through the dev sign-in and returns a client holding their session cookie.</summary>
    public async Task<HttpClient> SignInAsync(string email, string? name = null)
    {
        var client = CreateClient();
        var response = await client.PostJsonAsync("/api/auth/dev", new DevSignInRequest(name ?? Validation.NameFromEmail(email), email));
        response.EnsureSuccessStatusCode();
        return client;
    }

    /// <summary>Direct database access, for state the API can't reach yet (payments).</summary>
    public async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { if (Directory.Exists(ProofsPath)) Directory.Delete(ProofsPath, recursive: true); } catch (IOException) { }
    }
}

/// <summary>Stands in for Google: a token is valid only if a test registered it.</summary>
public sealed class FakeGoogle : IGoogleIdTokenValidator
{
    private readonly Dictionary<string, GoogleIdentity> tokens = [];

    public string Issue(string email, bool verified = true, string? name = null, string? subject = null, string? hosted = "mail.ugm.ac.id")
    {
        var token = $"token-{Guid.NewGuid():N}";
        lock (tokens) tokens[token] = new GoogleIdentity(subject ?? $"sub-{email}", email, verified, name, hosted);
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
