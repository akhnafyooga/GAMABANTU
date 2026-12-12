using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace GAMABANTU.Api.Auth;

/// <summary>Claims taken from a verified Google ID token. <paramref name="HostedDomain"/> is Google's own proof that the account belongs to an organisation.</summary>
public sealed record GoogleIdentity(string Subject, string Email, bool EmailVerified, string? Name, string? HostedDomain);

public interface IGoogleIdTokenValidator
{
    /// <summary>Returns null when the token is missing, malformed, expired, or not issued by Google for this app.</summary>
    Task<GoogleIdentity?> ValidateAsync(string? idToken, CancellationToken ct);
}

/// <summary>Verifies ID tokens from Google Identity Services against Google's published signing keys.</summary>
public sealed class GoogleIdTokenValidator(IConfiguration config, ILogger<GoogleIdTokenValidator> log) : IGoogleIdTokenValidator
{
    private static readonly ConfigurationManager<OpenIdConnectConfiguration> Discovery = new(
        "https://accounts.google.com/.well-known/openid-configuration",
        new OpenIdConnectConfigurationRetriever(),
        new HttpDocumentRetriever { RequireHttps = true });

    private readonly JsonWebTokenHandler handler = new();

    public async Task<GoogleIdentity?> ValidateAsync(string? idToken, CancellationToken ct)
    {
        var clientId = config["Auth:Google:ClientId"];
        if (string.IsNullOrWhiteSpace(clientId))
        {
            log.LogError("Auth:Google:ClientId is not configured; Google sign-in is disabled.");
            return null;
        }
        if (string.IsNullOrWhiteSpace(idToken)) return null;

        var oidc = await Discovery.GetConfigurationAsync(ct);
        var result = await handler.ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidIssuers = ["https://accounts.google.com", "accounts.google.com"],
            ValidAudience = clientId,
            IssuerSigningKeys = oidc.SigningKeys,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.FromMinutes(2),
        });
        if (!result.IsValid)
        {
            log.LogInformation(result.Exception, "Rejected Google ID token.");
            if (result.Exception is SecurityTokenSignatureKeyNotFoundException) Discovery.RequestRefresh();
            return null;
        }

        object? Claim(string name) => result.Claims.TryGetValue(name, out var value) ? value : null;
        var sub = Claim("sub") as string;
        var email = Claim("email") as string;
        if (string.IsNullOrEmpty(sub) || string.IsNullOrEmpty(email)) return null;
        var verified = Claim("email_verified") switch
        {
            bool b => b,
            string s => bool.TryParse(s, out var b) && b,
            _ => false,
        };
        return new GoogleIdentity(sub, email, verified, Claim("name") as string, Claim("hd") as string);
    }
}
