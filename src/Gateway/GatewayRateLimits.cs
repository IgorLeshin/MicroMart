namespace Gateway;

// Single source of truth for NFR-SEC-03's rate limit, so Program.cs and
// Gateway.Tests agree on the same numbers instead of duplicating them.
public static class GatewayRateLimits
{
    public const int PermitLimit = 20;
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(10);
}
