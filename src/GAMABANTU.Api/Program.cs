using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using GAMABANTU.Api;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Endpoints;
using GAMABANTU.Api.Flow;
using GAMABANTU.Api.Payments;
using GAMABANTU.Api.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
if (builder.Configuration["PORT"] is { Length: > 0 } port) builder.WebHost.UseUrls($"http://*:{port}"); // Railway picks the port.

builder.Services.AddHealthChecks();
builder.Services.AddSessionAuth(builder.Configuration, builder.Environment);
builder.Services.AddSingleton<IGoogleIdTokenValidator, GoogleIdTokenValidator>();

// Photos go to Supabase once both settings are there. A folder on this computer is only for trying things out.
var (supabaseUrl, supabaseKey) = (builder.Configuration["Supabase:Url"], builder.Configuration["Supabase:ServiceKey"]);
if (supabaseUrl is { Length: > 0 } && supabaseKey is { Length: > 0 })
    builder.Services.AddHttpClient<IPhotoStore, SupabasePhotoStore>(http => SupabasePhotoStore.Configure(http, supabaseUrl, supabaseKey));
else if (supabaseUrl is { Length: > 0 } || supabaseKey is { Length: > 0 } || builder.Environment.IsProduction())
    throw new InvalidOperationException("Set both Supabase:Url and Supabase:ServiceKey.");
else builder.Services.AddSingleton<IPhotoStore, FilePhotoStore>();

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddSingleton<SupportTeam>();
builder.Services.AddScoped<FlowService>();
MidtransClient.AddressFrom(builder.Configuration); // Wrong address: don't start.
builder.Services.AddHttpClient<MidtransClient>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddSingleton<PaymentWorker>();
builder.Services.AddHostedService(s => s.GetRequiredService<PaymentWorker>());
builder.Services.AddScoped<OldPhotos>();
builder.Services.AddScoped<OldDemos>();
builder.Services.AddSingleton<OldPhotosWorker>();
builder.Services.AddHostedService(s => s.GetRequiredService<OldPhotosWorker>());
builder.Services.AddMemoryCache();

// One person can't post, claim or send cards without end. Signing in is limited by address. Netlify tells us the address; someone who
// calls the API directly can make one up, but there is no password here to guess.
builder.Services.AddRateLimiter(o =>
{
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
    {
        if (HttpMethods.IsGet(http.Request.Method)) return RateLimitPartition.GetNoLimiter("");
        var who = http.User.UserId();
        if (who is null && http.Request.Path.StartsWithSegments("/api/auth")) who = $"address {http.Request.Headers["X-Nf-Client-Connection-Ip"].FirstOrDefault() ?? http.Connection.RemoteIpAddress?.ToString()}";
        return who is null ? RateLimitPartition.GetNoLimiter("") : RateLimitPartition.GetFixedWindowLimiter(who, _ => new() { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) });
    });
    o.OnRejected = (c, _) => new(Results.Problem("That’s a lot at once. Wait a minute and try again.", statusCode: StatusCodes.Status429TooManyRequests).ExecuteAsync(c.HttpContext));
});

// PostgreSQL everywhere. "Database:InMemory" uses SQLite instead, for quick tests and for running without any setup: a private
// shared-cache database that lives as long as the kept-open connection, where each request gets its own connection.
var inMemory = builder.Configuration.GetValue<bool>("Database:InMemory");
if (inMemory)
{
    var connection = $"Data Source=gamabantu-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    var keepAlive = new SqliteConnection(connection);
    keepAlive.Open();
    builder.Services.AddSingleton(keepAlive);
    builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(connection));
}
else
{
    var connection = builder.Configuration.GetConnectionString("Default")
        ?? throw new InvalidOperationException("Set ConnectionStrings:Default, or Database:InMemory to try it without PostgreSQL.");
    builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connection, p => p.MigrationsHistoryTable("__EFMigrationsHistory", AppDbContext.Schema)));
}

// The test payment, test decisions and sign-in without Google. Never in Production.
var testTools = !builder.Environment.IsProduction() && builder.Configuration.GetValue<bool>("TestTools");

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (inMemory) await db.Database.EnsureCreatedAsync();
    else await db.Database.MigrateAsync();
    if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Database:Seed")) await DevSeed.RunAsync(db);
}

app.Use(async (http, next) =>
{
    try
    {
        await next(http);
    }
    catch (PhotoStoreException e) when (!http.Response.HasStarted)
    {
        app.Logger.LogError(e, "Photo storage failed.");
        http.Response.Clear();
        await Results.Problem(PhotoStoreException.Sorry, statusCode: StatusCodes.Status503ServiceUnavailable).ExecuteAsync(http);
    }
    catch (PaymentsDownException e) when (!http.Response.HasStarted)
    {
        app.Logger.LogError(e, "Midtrans failed.");
        http.Response.Clear();
        await Replies.Unavailable(PaymentsDownException.Sorry).ExecuteAsync(http);
    }
});
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapHealthChecks("/health");
app.MapMarketplace();
app.MapUpdates(testTools);
app.MapTasks();
app.MapPayments();
app.MapChat();
app.MapEarnings();
app.MapSupport();
app.MapAccount(devSignIn: testTools);
app.MapTestTools(testTools);
app.MapFallback("/api/{**path}", () => Replies.NotFound("This address doesn’t exist."));
if (app.Environment.IsDevelopment() && app.Configuration["Website"] is { Length: > 0 } website) app.MapWebsite(website);

app.Run();

/// <summary>Exposed for integration tests.</summary>
public partial class Program;
