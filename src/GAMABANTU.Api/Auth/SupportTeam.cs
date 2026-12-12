using GAMABANTU.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Auth;

/// <summary>Who is in support: the UGM emails in "Support:Emails", separated by commas. Nobody when it is empty.</summary>
public sealed class SupportTeam(IConfiguration config)
{
    public List<string> Emails { get; } =
        [.. (config["Support:Emails"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(e => e.ToLowerInvariant())];

    public bool Has(UserEntity? user) => user is not null && Emails.Contains(user.Email);

    public async Task<bool> HasAsync(AppDbContext db, string? userId, CancellationToken ct) =>
        userId is not null && Emails.Count > 0 && Has(await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct));
}
