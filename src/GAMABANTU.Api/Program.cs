using System.Text.Json.Serialization;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Endpoints;
using GAMABANTU.Api.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();
builder.Services.AddSessionAuth(builder.Configuration, builder.Environment);
builder.Services.AddSingleton<IGoogleIdTokenValidator, GoogleIdTokenValidator>();
builder.Services.AddSingleton<IProofStore, FileProofStore>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// SQLite for local development and tests. "Database:InMemory" uses a private shared-cache database that lives
// as long as the kept-open connection; each request gets its own connection, so concurrent requests are safe.
if (builder.Configuration.GetValue<bool>("Database:InMemory"))
{
    var inMemory = $"Data Source=gamabantu-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    var keepAlive = new SqliteConnection(inMemory);
    keepAlive.Open();
    builder.Services.AddSingleton(keepAlive);
    builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(inMemory));
}
else
{
    builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(builder.Configuration.GetConnectionString("Default") ?? "Data Source=gamabantu.db"));
}

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (app.Configuration.GetValue<bool>("Database:InMemory")) await db.Database.EnsureCreatedAsync();
    else await db.Database.MigrateAsync();
    if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Database:Seed")) await DevSeed.RunAsync(db);
}

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapMarketplace();
app.MapTasks();
// Name-and-email sign-in without Google. Never enabled in Production.
app.MapAccount(devSignIn: !app.Environment.IsProduction() && app.Configuration.GetValue<bool>("Auth:DevSignIn"));

app.Run();

/// <summary>Exposed for integration tests.</summary>
public partial class Program;
