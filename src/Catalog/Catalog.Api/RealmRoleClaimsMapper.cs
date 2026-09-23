using System.Security.Claims;
using System.Text.Json;

namespace Catalog.Api;

// Keycloak's built-in "roles" client scope puts realm roles in a nested
// realm_access.roles claim (a raw JSON array string), not as individual role
// claims - ASP.NET Core's [Authorize(Roles=..)]/User.IsInRole() only
// understand flat ClaimTypes.Role claims. Small, deliberate duplicate of
// Gateway's Auth/RealmRoleClaimsMapper.cs: services don't share code beyond
// minimal infrastructure (04-engineering-handbook.md), and unlike Gateway's
// version (which has to dig into a separately-issued access token because
// its own principal comes from the ID token), the JWT bearer handler here
// validates the access token directly, so realm_access is already on
// context.Principal - simpler, not just a copy-paste.
public static class RealmRoleClaimsMapper
{
    public static void AddRealmRoles(ClaimsIdentity identity)
    {
        var realmAccess = identity.FindFirst("realm_access")?.Value;
        if (realmAccess is null)
        {
            return;
        }

        using var document = JsonDocument.Parse(realmAccess);
        if (!document.RootElement.TryGetProperty("roles", out var roles))
        {
            return;
        }

        foreach (var role in roles.EnumerateArray())
        {
            // Defensive, not reachable today (a signature-verified,
            // Keycloak-issued token): a non-string element would otherwise
            // throw NullReferenceException/InvalidOperationException here,
            // inside OnTokenValidated - harmless (the handler's own
            // try/catch turns that into a 401, not a crash) but cheap to
            // avoid outright rather than rely on that safety net.
            if (role.ValueKind == JsonValueKind.String)
            {
                identity.AddClaim(new Claim(ClaimTypes.Role, role.GetString()!));
            }
        }
    }
}
