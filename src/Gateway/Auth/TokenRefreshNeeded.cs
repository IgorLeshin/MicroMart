using System.Globalization;
using Microsoft.AspNetCore.Authentication;

namespace Gateway.Auth;

// Pure predicate: whether OnValidatePrincipal (Program.cs) should attempt a
// token refresh before letting a request proceed. A buffer, not an exact
// equality check against "now", means a request is never handed a token
// that's about to die mid-flight to a downstream service - the same
// fail-before-the-caller-notices instinct as the rate limiter rejecting
// cheaply and early.
public static class TokenRefreshNeeded
{
    private static readonly TimeSpan ExpiryBuffer = TimeSpan.FromSeconds(30);

    public static bool Check(AuthenticationProperties properties, DateTimeOffset now)
    {
        var expiresAtValue = properties.GetTokenValue("expires_at");
        if (expiresAtValue is null
            || !DateTimeOffset.TryParse(expiresAtValue, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expiresAt))
        {
            // No access token on this ticket at all (e.g. a principal signed
            // in without SaveTokens-style properties) - nothing to refresh.
            return false;
        }

        return now >= expiresAt - ExpiryBuffer;
    }
}
