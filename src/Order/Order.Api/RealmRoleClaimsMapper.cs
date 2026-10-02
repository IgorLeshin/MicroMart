using System.Security.Claims;
using System.Text.Json;

namespace Order.Api;

// Keycloak puts realm roles in a nested realm_access.roles claim (a raw
// JSON array string); ASP.NET Core role checks only understand flat
// ClaimTypes.Role claims. Same deliberate per-service copy as
// Catalog.Api/Inventory.Api: phase 6 adds the first admin-only order
// operations (completeOrder, cancelling any order - order.openapi.yaml).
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
