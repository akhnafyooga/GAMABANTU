using GAMABANTU.Api.Data;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Endpoints;

public static class MarketplaceEndpoints
{
    public static IEndpointRouteBuilder MapMarketplace(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/catalog/categories", () => Catalog.Categories.Select(c => new { c.Key, c.Name, c.Blurb, c.FromPrice }));
        api.MapGet("/catalog/spots", () => Catalog.Spots.Select(s => s.Name));

        // Open jobs feed for Taskers.
        api.MapGet("/tasks", async (AppDbContext db, string? q, Category? category, int? minPrice, int? maxPrice, string? sort) =>
        {
            var query = db.Tasks.AsNoTracking().Where(t => t.Status == JobStatus.Open);
            if (category is { } c) query = query.Where(t => t.Category == c);
            if (minPrice is { } min) query = query.Where(t => t.Price >= min);
            if (maxPrice is { } max) query = query.Where(t => t.Price <= max);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = $"%{q.Trim()}%";
                query = query.Where(t => EF.Functions.Like(t.Title, term) || EF.Functions.Like(t.Details, term) || EF.Functions.Like(t.Location, term));
            }
            query = sort switch
            {
                TaskSort.HighestPay => query.OrderByDescending(t => t.Price),
                TaskSort.LowestPay => query.OrderBy(t => t.Price),
                _ => query.OrderByDescending(t => t.CreatedAt),
            };
            var list = await query.Take(100).ToListAsync();
            return list.Select(t => t.ToDto());
        });

        api.MapGet("/tasks/{id:int}", async (AppDbContext db, int id) =>
            await db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id) is { } t ? Results.Ok(t.ToDto()) : Results.NotFound());

        api.MapGet("/people/{id}", async (AppDbContext db, string id) =>
        {
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
            if (user is null) return Results.NotFound();

            var tasksDone = await db.Tasks.CountAsync(t => t.TaskerId == id && t.Status == JobStatus.Completed);
            var reviews = await db.Reviews.AsNoTracking().Where(r => r.ToId == id).OrderByDescending(r => r.At).ToListAsync();
            var names = await db.Users.AsNoTracking()
                .Where(u => reviews.Select(r => r.FromId).Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.Name);

            var rating = new RatingSummary(reviews.Count == 0 ? 0 : reviews.Average(r => r.Stars), reviews.Count);
            var views = reviews.Select(r => new ReviewView(r.Stars, r.Comment, r.At, r.FromId, names.GetValueOrDefault(r.FromId, "UGM student"))).ToList();
            return Results.Ok(new PersonProfile(user.ToPerson(tasksDone), rating, views));
        });

        return app;
    }
}
