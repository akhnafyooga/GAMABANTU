using System.Text.Json.Serialization;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Endpoints;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();
builder.Services.AddSessionAuth(builder.Configuration, builder.Environment);
builder.Services.AddSingleton<IGoogleIdTokenValidator, GoogleIdTokenValidator>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// SQLite for local development and tests. "Database:InMemory" keeps one open in-memory connection.
if (builder.Configuration.GetValue<bool>("Database:InMemory"))
{
    var keepAlive = new SqliteConnection("DataSource=:memory:");
    keepAlive.Open();
    builder.Services.AddSingleton(keepAlive);
    builder.Services.AddDbContext<AppDbContext>((sp, o) => o.UseSqlite(sp.GetRequiredService<SqliteConnection>()));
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
// Name-and-email sign-in without Google. Never enabled in Production.
app.MapAccount(devSignIn: !app.Environment.IsProduction() && app.Configuration.GetValue<bool>("Auth:DevSignIn"));

app.Run();

/// <summary>Exposed for integration tests.</summary>
public partial class Program;
