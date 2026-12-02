using GAMABANTU.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHealthChecks();

var app = builder.Build();
app.MapHealthChecks("/health");

// Reference data comes from GAMABANTU.Shared, the same contracts the client uses.
// Task, payment, notification and earnings endpoints are planned in docs/02-architecture.md.
var api = app.MapGroup("/api");
api.MapGet("/catalog/categories", () => Catalog.Categories.Select(c => new { c.Key, c.Name, c.Blurb, c.FromPrice }));
api.MapGet("/catalog/spots", () => Catalog.Spots.Select(s => s.Name));

app.Run();
