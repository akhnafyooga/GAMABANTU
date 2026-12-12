using System.Security.Claims;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Shared;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Endpoints;

/// <summary>Withdrawing is a simulation: it is written down, but no real money moves (docs/07, section 1).</summary>
public static class EarningsEndpoints
{
    public static IEndpointRouteBuilder MapEarnings(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/earnings/withdraw", async (ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == principal.UserId(), ct) is not { } me) return Results.Unauthorized();
            if (me.PayoutBank is null) return Replies.Invalid("Add your bank account first.");

            // Each payout can be taken by one withdrawal only. Pressing twice leaves nothing for the second one.
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var w = new WithdrawalEntity { UserId = me.Id, Bank = me.PayoutBank, AccountNumber = me.PayoutAccountNumber ?? "", AccountName = me.PayoutAccountName ?? "", At = DateTime.UtcNow };
            db.Withdrawals.Add(w);
            await db.SaveChangesAsync(ct);
            await db.Payouts.Where(p => p.UserId == me.Id && !p.Withdrawn)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Withdrawn, true).SetProperty(p => p.WithdrawalId, w.Id), ct);
            w.Amount = await db.Payouts.Where(p => p.WithdrawalId == w.Id).SumAsync(p => p.Amount, ct);
            if (w.Amount == 0) return Replies.Conflict("There is nothing to withdraw."); // Nothing is saved.
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new WithdrawReply(w.Amount));
        }).RequireAuthorization();

        return app;
    }
}
