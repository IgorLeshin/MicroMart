using System.Security.Claims;
using System.Text.Json;

namespace Inventory.Api;

// Keycloak's built-in "roles" client scope puts realm roles in a nested
// realm_access.roles claim (a raw JSON array string), not as individual role
// claims - ASP.NET Core's [Authorize(Roles=..)]/User.IsInRole() only
// understand flat ClaimTypes.Role claims. Small, deliberate duplicate of
// Catalog.Api/RealmRoleClaimsMapper.cs (itself a duplicate of Gateway's): the
// whole API is admin-only (inventory.openapi.yaml's top-level
// `security: [bearerAuth: [admin]]`), so this mapping is needed here too.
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
            if (role.ValueKind == JsonValueKind.String)
            {
                identity.AddClaim(new Claim(ClaimTypes.Role, role.GetString()!));
            }
        }
    }
}
