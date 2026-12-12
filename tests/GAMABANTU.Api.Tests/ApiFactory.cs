using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Shared;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace GAMABANTU.Api.Tests;

/// <summary>
/// Runs the real API against a fresh database with the demo marketplace: SQLite in memory, or PostgreSQL when
/// TEST_POSTGRES holds a connection string. Each test class gets its own database.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly string? Postgres = Environment.GetEnvironmentVariable("TEST_POSTGRES") is { Length: > 0 } p ? p : null;
    private readonly string database = $"gamabantu_test_{Guid.NewGuid():N}";
    private int students;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        if (Postgres is null) builder.UseSetting("Database:InMemory", "true");
        else builder.UseSetting("ConnectionStrings:Default", $"{Postgres};Database={database}");
        builder.UseSetting("Database:Seed", "true");
        builder.UseSetting("TestTools", "true");
        builder.UseSetting("TestMode", TestMode ? "true" : "false");
        builder.UseSetting("Support:Emails", "support@ugm.ac.id, Support2@ugm.ac.id");
        builder.UseSetting("Storage:PhotosPath", PhotosPath);
        builder.UseSetting("Midtrans:ServerKey", Midtrans is null ? "" : FakeMidtrans.ServerKey);
        builder.UseSetting("Midtrans:SignatureKey", Midtrans is null ? "" : FakeMidtrans.SignatureKey);
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<IGoogleIdTokenValidator>(Google);
            // Tests run the payment work themselves, at a known moment.
            foreach (var worker in s.Where(d => d.ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService) && d.ImplementationFactory?.Method.Module.Assembly == typeof(Program).Assembly).ToList()) s.Remove(worker);
            if (Midtrans is { } midtrans) s.AddHttpClient<GAMABANTU.Api.Payments.MidtransClient>().ConfigurePrimaryHttpMessageHandler(() => midtrans).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
        });
    }

    /// <summary>Every client has its own address, so the sign-in limit only counts where a test wants it.</summary>
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Add("X-Nf-Client-Connection-Ip", Guid.NewGuid().ToString());
    }

    /// <summary>Off, so the tests check the real rules.</summary>
    public virtual bool TestMode => false;

    /// <summary>Null: only the test payment.</summary>
    public virtual FakeMidtrans? Midtrans => null;

    public FakeGoogle Google { get; } = new();

    public string PhotosPath { get; } = Path.Combine(Path.GetTempPath(), $"gamabantu-photos-{Guid.NewGuid():N}");

    /// <summary>Signs in a seeded or new user through the dev sign-in and returns a client holding their session cookie.</summary>
    public async Task<HttpClient> SignInAsync(string email, string? name = null)
    {
        var client = CreateClient();
        var response = await client.PostJsonAsync("/api/auth/dev", new DevSignInRequest(name ?? Validation.NameFromEmail(email), email));
        response.EnsureSuccessStatusCode();
        return client;
    }

    /// <summary>A new student with a finished account and a checked card.</summary>
    public async Task<HttpClient> StudentAsync()
    {
        var n = Interlocked.Increment(ref students);
        var client = await SignInAsync($"student{n}@mail.ugm.ac.id", "Test Student");
        (await client.PutJsonAsync("/api/me/setup", new SetupRequest(4, Done: true))).EnsureSuccessStatusCode();
        var card = await (await client.PostJsonAsync("/api/me/student-card", Card($"24/{700000 + n}/TK/{70000 + n}"))).ReadAsync<UserAccount>();
        Assert.Equal(CardState.Checked, card.Card.State);
        return client;
    }

    public static CardForm Card(string nim, string name = "Test Student", string? read = null) =>
        new(CardKind.Student, name, nim, "data:image/jpeg;base64," + Convert.ToBase64String([0xFF, 0xD8, 0xFF, 0xDA, 0x00, 0x02, 0x01, 0xFF, 0xD9]), read ?? nim, Agreed: true);

    /// <summary>Direct database access, to move time.</summary>
    public async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Postgres is not null)
        {
            using var connection = new Npgsql.NpgsqlConnection($"{Postgres};Database=postgres;Pooling=false");
            connection.Open();
            using var drop = new Npgsql.NpgsqlCommand($"DROP DATABASE IF EXISTS {database} WITH (FORCE)", connection);
            drop.ExecuteNonQuery();
        }
        try { if (Directory.Exists(PhotosPath)) Directory.Delete(PhotosPath, recursive: true); } catch (IOException) { }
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
