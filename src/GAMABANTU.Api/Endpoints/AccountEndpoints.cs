using System.Security.Claims;
using GAMABANTU.Api.Auth;
using GAMABANTU.Api.Data;
using GAMABANTU.Shared;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Endpoints;

public static class AccountEndpoints
{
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
                if (Validation.UgmEmail(body.Email) is { } error) return Results.ValidationProblem(Errors(("email", error)));
                var user = (await FindOrCreateAsync(db, body.Email, body.Name, subject: null, ct))!;
                await Session.SignInAsync(http, user.Id);
                return Results.Ok(user.ToAccount());
            });
        }

        auth.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync();
            return Results.NoContent();
        });

        var me = app.MapGroup("/api/me").RequireAuthorization();

        me.MapGet("", async (ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
            await CurrentAsync(principal, db, ct) is { } user ? Results.Ok(user.ToAccount()) : Results.Unauthorized());

        me.MapPut("/onboarding", async (OnboardingRequest body, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await CurrentAsync(principal, db, ct) is not { } user) return Results.Unauthorized();
            if (Validation.WhatsApp(body.WhatsApp) is { } error) return Results.ValidationProblem(Errors(("whatsApp", error)));

            user.WhatsApp = Validation.NormalizePhone(body.WhatsApp);
            user.Mode = body.Mode;
            user.Onboarded = true;
            await db.SaveChangesAsync(ct);
            return Results.Ok(user.ToAccount());
        });

        me.MapPut("", async (ProfileRequest body, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await CurrentAsync(principal, db, ct) is not { } user) return Results.Unauthorized();
            var name = body.Name?.Trim() ?? "";
            var errors = Errors(
                ("name", name.Length is 0 or > 100 ? "Enter your name (up to 100 characters)." : null),
                ("whatsApp", Validation.WhatsApp(body.WhatsApp)));
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            user.Name = name;
            user.WhatsApp = Validation.NormalizePhone(body.WhatsApp);
            user.Mode = body.Mode;
            var prefs = body.Prefs ?? new NotificationPrefs();
            user.NotifyPayments = prefs.Payments;
            user.NotifyClaims = prefs.Claims;
            user.NotifyPayouts = prefs.Payouts;
            user.NotifyNearbyJobs = prefs.NearbyJobs;
            await db.SaveChangesAsync(ct);
            return Results.Ok(user.ToAccount());
        });

        me.MapPut("/payout-account", async (PayoutAccount body, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            if (await CurrentAsync(principal, db, ct) is not { } user) return Results.Unauthorized();
            var holder = body.AccountName?.Trim() ?? "";
            var errors = Errors(
                ("bank", Catalog.Banks.Contains(body.Bank) ? null : "Choose a bank from the list."),
                ("accountNumber", Validation.BankAccount(body.AccountNumber)),
                ("accountName", holder.Length is 0 or > 100 ? "Enter the account holder's name." : null));
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            user.PayoutBank = body.Bank;
            user.PayoutAccountNumber = new string(body.AccountNumber.Where(char.IsDigit).ToArray());
            user.PayoutAccountName = holder;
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

    private static Dictionary<string, string[]> Errors(params (string Field, string? Message)[] checks) =>
        checks.Where(c => c.Message is not null).ToDictionary(c => c.Field, c => new[] { c.Message! });
}
