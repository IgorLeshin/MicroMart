using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;

namespace Gateway.Auth;

// Extracted from Program.cs's CookieAuthenticationOptions.Events (PR-0037,
// code-reviewer finding: keeps the event handler itself under CLAUDE.md's
// 50-line function limit, and makes the orchestration readable apart from
// its DI wiring). Runs on every authenticated request (not just sign-in):
// the realm's access token dies after 5 minutes
// (deploy/compose/keycloak/micromart-realm.json), while the session cookie's
// own default lifetime is measured in days - without this, /bff/user keeps
// saying "logged in" while every Bearer-forwarded call to Catalog/Basket
// silently starts 401ing a few minutes into a real session (found in the
// Phase 2 closing review, PR-0037).
public sealed class TokenRefreshValidator(string clientId, string clientSecret, string publicHost)
{
    public async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        if (context.Properties is null || !TokenRefreshNeeded.Check(context.Properties, DateTimeOffset.UtcNow))
        {
            return;
        }

        var refreshToken = context.Properties.GetTokenValue("refresh_token");
        if (refreshToken is null)
        {
            await SignOutAsync(context);
            return;
        }

        var oidcOptions = context.HttpContext.RequestServices
            .GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
            .Get(OpenIdConnectDefaults.AuthenticationScheme);
        var configuration = await oidcOptions.ConfigurationManager!.GetConfigurationAsync(context.HttpContext.RequestAborted);
        var httpClient = context.HttpContext.RequestServices.GetRequiredService<IHttpClientFactory>().CreateClient();

        // Not de-duplicated across concurrent requests on the same session
        // (code-reviewer/security-reviewer, PR-0037, independently): two
        // parallel requests near expiry can both refresh using the same
        // refresh_token. Harmless today only because the realm's
        // revokeRefreshToken is false (deploy/compose/keycloak/micromart-
        // realm.json) - Keycloak accepts reuse of a not-yet-rotated refresh
        // token, so both calls succeed (last ShouldRenew wins, no
        // sign-out). If refresh-token rotation is ever turned on, this needs
        // per-session serialization first - the rejected refresh would
        // otherwise force-sign-out a legitimately active session, not just
        // a dead one.
        var result = await KeycloakTokenRefresher.RefreshAsync(
            httpClient, configuration.TokenEndpoint, clientId, clientSecret, refreshToken, publicHost, context.HttpContext.RequestAborted);

        if (!result.Success)
        {
            await SignOutAsync(context);
            return;
        }

        context.Properties.UpdateTokenValue("access_token", result.AccessToken!);
        context.Properties.UpdateTokenValue("refresh_token", result.RefreshToken ?? refreshToken);
        if (result.IdToken is not null)
        {
            context.Properties.UpdateTokenValue("id_token", result.IdToken);
        }

        context.Properties.UpdateTokenValue("expires_at", result.ExpiresAt!.Value.ToString("o", CultureInfo.InvariantCulture));

        // Persists the updated properties back into the ticket store
        // (SessionStore in Program.cs) - the browser's opaque cookie key
        // doesn't need to change, only what it points at server-side.
        context.ShouldRenew = true;
    }

    private static async Task SignOutAsync(CookieValidatePrincipalContext context)
    {
        // Refresh token missing or dead (expired, revoked, or Keycloak
        // unreachable/timed out) - don't leave a session cookie that will
        // keep failing silently until it hits its own 14-day default
        // expiry; sign out now instead.
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
