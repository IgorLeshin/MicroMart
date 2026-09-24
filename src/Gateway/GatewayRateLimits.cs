namespace Gateway;

// Single source of truth for NFR-SEC-03's rate limit, so Program.cs and
// Gateway.Tests agree on the same numbers instead of duplicating them.
public static class GatewayRateLimits
{
    // Was 20 (PR-0030), tuned only against curl/direct-request testing - a
    // single real SPA page load alone costs 3 requests (/bff/user,
    // /api/v1/categories, /api/v1/products), and a login round trip adds
    // more (/bff/login, /signin-oidc, then another full page load). Proven
    // live (stage 8 E2E) that 20 starves a single realistic browsing
    // session almost immediately - worse, once rejected, TanStack Query's
    // default retry-with-backoff keeps consuming the same exhausted
    // per-IP budget, so the client never recovers on its own. 100 gives a
    // normal session (including this repo's own login+browse+logout E2E
    // flow) comfortable headroom while still bounding an actual flood -
    // Keycloak's own brute-force protection (realm config) is the real
    // defense against credential attacks specifically, not this limiter.
    public const int PermitLimit = 100;
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(10);
}
