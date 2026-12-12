using System.Security.Claims;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Api.Flow;
using GAMABANTU.Api.Storage;
using GAMABANTU.Shared;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Endpoints;

public static class AccountEndpoints
{
    /// <summary>The folder for card photos that wait for support.</summary>
    public const string Cards = SupabasePhotoStore.CardsFolder;

    public static void Accept(UserEntity user)
    {
        (user.CardState, user.CardCheckedAt, user.CardPhoto, user.CardReason) = (CardState.Checked, DateTime.UtcNow, null, "");
        user.Nim = user.CardNim.Length > 0 ? user.CardNim : null;
        user.Faculty = user.CardKind == CardKind.Staff ? "UGM staff" : StudentCards.Faculty(user.CardNim) ?? "UGM student";
    }

    /// <summary>Support's answer about a card. Either way the photo goes. Returns why it didn't work, or null.</summary>
    public static async Task<string?> DecideCardAsync(UserEntity user, bool ok, string reason, AppDbContext db, FlowService flow, IPhotoStore store, CancellationToken ct)
    {
        const string nimUsed = "Another account already uses this NIM.";
        if (user.CardState != CardState.Waiting) return "Someone already decided about this card.";
        if (ok && user.CardNim.Length > 0 && await db.Users.AnyAsync(u => u.Nim == user.CardNim && u.Id != user.Id, ct)) return nimUsed;
        var photo = user.CardPhoto;
        if (ok)
        {
            Accept(user);
            user.Name = user.CardName; // Others read "card checked" next to this name, so it has to be the one on the card.
            flow.Notify(user.Id, "Your student card is checked. You can post and claim now.", "account", NoticeKind.Info);
        }
        else
        {
            (user.CardState, user.CardPhoto, user.CardReason) = (CardState.Refused, null, reason);
            flow.Notify(user.Id, "We couldn’t check your student card. See why and try again.", "student-card", NoticeKind.Info);
        }
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (ok)
        {
            return nimUsed;
        }
        if (photo is not null) await store.DeleteAsync(Cards, photo, CancellationToken.None); // Also when the person closes the page now.
        return null;
    }

    public static IEndpointRouteBuilder MapAccount(this IEndpointRouteBuilder app, bool devSignIn)
    {
        var auth = app.MapGroup("/api/auth");

        // The client sends the ID token it got from Google Identity Services.
        auth.MapPost("/ugm", async (UgmSignInRequest body, IGoogleIdTokenValidator google, AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var identity = await google.ValidateAsync(body.IdToken, ct);
            if (identity is null) return Results.Problem("Google sign-in failed. Try again.", statusCode: StatusCodes.Status401Unauthorized);
            if (!identity.EmailVerified || !Validation.IsUgmAddress(identity.Email) || !Validation.UgmDomains.Contains(identity.HostedDomain, StringComparer.OrdinalIgnoreCase))
                return Results.Problem("Use your UGM Google account (ending in ugm.ac.id).", statusCode: StatusCodes.Status403Forbidden);

            var user = await FindOrCreateAsync(db, identity.Email, identity.Name, identity.Subject, ct);
            if (user is null) return Results.Problem("This UGM email is linked to a different Google account.", statusCode: StatusCodes.Status409Conflict);
            await Session.SignInAsync(http, user.Id);
            return Results.Ok(user.ToAccount());
        });

        // Sign-in by name and email without Google, for local runs and tests only.
        if (devSignIn)
        {
            auth.MapPost("/dev", async (DevSignInRequest body, AppDbContext db, HttpContext http, CancellationToken ct) =>
            {
                if (Validation.UgmEmail(body.Email) is { } error) return Replies.Invalid(error);
                var user = (await FindOrCreateAsync(db, body.Email, body.Name, subject: null, ct))!;
                await Session.SignInAsync(http, user.Id);
                return Results.Ok(user.ToAccount());
            });
        }

        // Test mode: two people of your own, see DemoAccounts.
        auth.MapPost("/demo", async (AppDbContext db, FlowService flow, HttpContext http, CancellationToken ct) =>
        {
            if (!flow.TestMode) return Replies.NotFound("The demo is closed.");
            if (await db.Users.CountAsync(u => u.Id.StartsWith(DemoAccounts.Prefix), ct) >= DemoAccounts.MostAtOnce)
                return Replies.Conflict("Too many people are trying the demo. Try again tomorrow.");
            var user = DemoAccounts.Add(db);
            await db.SaveChangesAsync(ct);
            await Session.SignInAsync(http, user.Id);
            return Results.Ok(user.ToAccount());
        });

        auth.MapPost("/demo/switch", async (ClaimsPrincipal principal, AppDbContext db, FlowService flow, HttpContext http, CancellationToken ct) =>
        {
            var id = DemoAccounts.OtherOf(principal.UserId());
            if (!flow.TestMode || id is null || await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id && u.DeletedAt == null, ct) is not { } other)
                return Replies.NotFound("This demo is over. Log out and start a new one.");
            await Session.SignInAsync(http, other.Id);
            return Results.Ok(other.ToAccount());
        }).RequireAuthorization();

        auth.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync();
            return Results.NoContent();
        });

        var me = app.MapGroup("/api/me").RequireAuthorization();

        me.MapGet("", async (ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
            await CurrentAsync(principal, db, ct) is { } user ? Results.Ok(user.ToAccount()) : Results.Unauthorized());

        me.MapPut("/setup", async (SetupRequest body, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await CurrentAsync(principal, db, ct) is not { } user) return Results.Unauthorized();
            user.SetupStep = Math.Clamp(body.Step, 2, 4);
            user.Onboarded |= body.Done;
            await db.SaveChangesAsync(ct);
            return Results.Ok(user.ToAccount());
        });

        me.MapPut("/about", async (AboutRequest body, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await CurrentAsync(principal, db, ct) is not { } user) return Results.Unauthorized();
            user.Mode = body.Mode;
            user.Jobs = [.. (body.Jobs ?? []).Where(Enum.IsDefined).Distinct()];
            user.Areas = [.. (body.Areas ?? []).Where(a => Catalog.Spots.Any(s => s.Name == a)).Distinct()];
            await db.SaveChangesAsync(ct);
            return Results.Ok(user.ToAccount());
        });

        me.MapPut("", async (ProfileRequest body, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await CurrentAsync(principal, db, ct) is not { } user) return Results.Unauthorized();
            var name = body.Name?.Trim() ?? "";
            if (name.Length is < 3 or > 100) return Replies.Invalid("Enter your full name.");

            // A checked name stays the name on the card.
            if (user.CardState is not (CardState.Checked or CardState.Waiting)) user.Name = name;
            user.Mode = body.Mode;
            var prefs = body.Prefs ?? new NotificationPrefs();
            user.NotifyPayments = prefs.Payments;
            user.NotifyClaims = prefs.Claims;
            user.NotifyPayouts = prefs.Payouts;
            user.NotifyNearbyJobs = prefs.NearbyJobs;
            await db.SaveChangesAsync(ct);
            return Results.Ok(user.ToAccount());
        });

        // Payments and finished tasks stay, without the name. Everything else about the person goes.
        me.MapDelete("", async (ClaimsPrincipal principal, AppDbContext db, FlowService flow, IPhotoStore store, HttpContext http, CancellationToken ct) =>
        {
            await flow.RunDueAsync(ct);
            if (await CurrentAsync(principal, db, ct) is not { } user) return Results.Unauthorized();
            var id = user.Id;
            var card = user.CardPhoto;

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            // First the person, so nothing new can start on this account while we look at the rest.
            (user.Name, user.Email, user.GoogleSubject, user.Faculty, user.DeletedAt) = (AccountRules.DeletedName, $"{id}@deleted.invalid", null, "", DateTime.UtcNow);
            (user.PayoutBank, user.PayoutAccountNumber, user.PayoutAccountName) = (null, null, null);
            (user.CardState, user.CardName, user.CardNim, user.CardReason, user.CardPhoto, user.CardSentAt, user.CardCheckedAt, user.Nim) = (CardState.None, "", "", "", null, null, null, null);
            (user.Jobs, user.Areas) = ([], []);
            await db.SaveChangesAsync(ct);

            var problem = AccountRules.CannotDelete(
                openTask: await db.Tasks.AnyAsync(t => (t.RequesterId == id || t.TaskerId == id) && t.Status != JobStatus.Completed && t.Status != JobStatus.Cancelled, ct),
                refundWaiting: await db.Refunds.AnyAsync(r => r.UserId == id && r.State != RefundState.Sent, ct),
                moneyToWithdraw: await db.Payouts.AnyAsync(p => p.UserId == id && !p.Withdrawn, ct));
            if (problem is null && await db.Reports.AnyAsync(r => r.HandledAt == null && db.Tasks.Any(t => t.Id == r.TaskId && (t.RequesterId == id || t.TaskerId == id)), ct))
                problem = "Support is still looking at one of your tasks. Try again when they’ve answered.";
            if (problem is null && await db.Checkouts.AnyAsync(c => c.ByMidtrans && c.Status == CheckoutStatus.Pending && db.Tasks.Any(t => t.Id == c.TaskId && t.RequesterId == id), ct))
                problem = "We’re still checking a payment of yours. Try again in an hour.";
            if (problem is not null) return Replies.Conflict(problem); // Nothing is saved.

            foreach (var t in await db.Tasks.Where(t => t.RequesterId == id).ToListAsync(ct))
                if (t.Place is { } place) t.Place = new Place(PlaceRules.Blur(place.Point).Lat, PlaceRules.Blur(place.Point).Lng, place.Area);
            await db.SaveChangesAsync(ct);
            await db.Withdrawals.Where(w => w.UserId == id).ExecuteUpdateAsync(s => s.SetProperty(w => w.AccountName, "").SetProperty(w => w.AccountNumber, ""), ct);
            await db.Notices.Where(n => n.UserId == id).ExecuteDeleteAsync(ct);
            await db.Reviews.Where(r => r.ToId == id).ExecuteDeleteAsync(ct);
            await db.Blocks.Where(b => b.ById == id || b.PersonId == id).ExecuteDeleteAsync(ct);
            await tx.CommitAsync(ct);

            await http.SignOutAsync();
            if (card is not null) await store.DeleteAsync(Cards, card, CancellationToken.None);
            return Results.NoContent();
        });

        me.MapPost("/student-card", async (CardForm body, ClaimsPrincipal principal, AppDbContext db, FlowService flow, IPhotoStore store, CancellationToken ct) =>
        {
            if (await CurrentAsync(principal, db, ct) is not { } user) return Results.Unauthorized();
            if (user.CardState is CardState.Checked or CardState.Waiting) return Replies.Conflict("We already have your card.");
            if (body.Name is null || body.Nim is null || !Enum.IsDefined(body.Kind)) return Replies.Invalid("Something is missing. Fill it in again.");
            if (StudentCards.Problem(body, DateTime.UtcNow) is { } problem) return Replies.Invalid(problem);
            if (body.Name.Length > 100) return Replies.Invalid("Write your full name.");
            if (TaskPhotos.Read(body.Photo) is not { } photo) return Replies.Invalid("We can’t open that photo. Use a JPG or PNG.");

            var nim = body.Kind == CardKind.Student ? StudentCards.CleanNim(body.Nim)! : "";
            var why = StudentCards.NeedsSupport(body, user.Name, nim.Length > 0 && await db.Users.AnyAsync(u => u.Nim == nim, ct));
            (user.CardKind, user.CardName, user.CardNim, user.CardSentAt, user.CardReason) = (body.Kind, body.Name.Trim(), nim, DateTime.UtcNow, why ?? "");
            if (why is null) Accept(user);
            else
            {
                (user.CardState, user.CardPhoto) = (CardState.Waiting, await store.SaveAsync(Cards, photo.Bytes, photo.Extension, ct)); // Kept only until support answers.
                await flow.TellSupportAsync("support?show=cards", "A student card is waiting for support.", ct);
            }
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException) when (why is null)
            {
                return Replies.Conflict("Another account already uses this NIM."); // Two accounts sent the same NIM at once.
            }
            return Results.Ok(user.ToAccount());
        });

        me.MapPut("/payout-account", async (PayoutAccount body, ClaimsPrincipal principal, AppDbContext db, FlowService flow, CancellationToken ct) =>
        {
            if (await CurrentAsync(principal, db, ct) is not { } user) return Results.Unauthorized();
            var holder = body.AccountName?.Trim() ?? "";
            if (!Catalog.Banks.Contains(body.Bank)) return Replies.Invalid("Choose a bank from the list.");
            if (Validation.BankAccount(body.AccountNumber) is { } number) return Replies.Invalid(number);
            if (holder.Length is 0 or > 100) return Replies.Invalid("Enter the account holder’s name.");

            user.PayoutBank = body.Bank;
            user.PayoutAccountNumber = new string(body.AccountNumber.Where(char.IsDigit).ToArray());
            user.PayoutAccountName = holder;
            await flow.SendRefundsAsync(user.Id, ct);
            await db.SaveChangesAsync(ct);
            return Results.Ok(user.ToAccount());
        });

        return app;
    }

    private static async Task<UserEntity?> CurrentAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        principal.UserId() is { } id ? await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) : null;

    /// <summary>Returns null when the email already belongs to a different Google account.</summary>
    private static async Task<UserEntity?> FindOrCreateAsync(AppDbContext db, string email, string? name, string? subject, CancellationToken ct)
    {
        email = email.Trim().ToLowerInvariant();
        var user = subject is null ? null : await db.Users.FirstOrDefaultAsync(u => u.GoogleSubject == subject, ct);
        user ??= await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

        if (user is null)
        {
            user = new UserEntity
            {
                Id = $"u{Guid.NewGuid():N}"[..17],
                Email = email,
                Name = string.IsNullOrWhiteSpace(name) ? Validation.NameFromEmail(email) : name.Trim(),
                JoinedAt = DateTime.UtcNow,
                GoogleSubject = subject,
            };
            db.Users.Add(user);
        }
        else if (subject is not null)
        {
            if (user.GoogleSubject is not null && user.GoogleSubject != subject) return null;
            user.GoogleSubject = subject;
            user.Email = email; // Google is the source of truth for the address.
        }

        await db.SaveChangesAsync(ct);
        return user;
    }
}
