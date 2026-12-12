using System.Security.Claims;
using GAMABANTU.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace GAMABANTU.Api.Auth;

public static class Session
{
    public const string CookieName = "gamabantu.session";

    public static IServiceCollection AddSessionAuth(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        // Session cookies are encrypted with these keys. They are kept in the database, so restarts don't sign everyone out.
        services.AddDataProtection().SetApplicationName("GAMABANTU").PersistKeysToDbContext<AppDbContext>();

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(o =>
            {
                o.Cookie.Name = CookieName;
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Lax;
                // Local runs and tests use plain http.
                o.Cookie.SecurePolicy = env.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
                o.ExpireTimeSpan = TimeSpan.FromDays(30);
                o.SlidingExpiration = true;
                // An API answers with status codes, not redirects to a login page.
                // Other phones and browsers are signed out too when someone deletes their account.
                o.Events.OnValidatePrincipal = async c =>
                {
                    var db = c.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                    var id = c.Principal?.UserId();
                    if (!await db.Users.AnyAsync(u => u.Id == id && u.DeletedAt == null, c.HttpContext.RequestAborted)) c.RejectPrincipal();
                };
                o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
                o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
            });
        services.AddAuthorization();
        return services;
    }

    public static Task SignInAsync(HttpContext http, string userId)
    {
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], CookieAuthenticationDefaults.AuthenticationScheme);
        return http.SignInAsync(new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
    }

    public static string? UserId(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);
}
