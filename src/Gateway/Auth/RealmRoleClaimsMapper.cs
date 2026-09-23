using System.Security.Claims;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Gateway.Auth;

// Keycloak's built-in "roles" client scope maps realm_access onto the access
// token only, not the ID token (id.token.claim is false on that mapper by
// default - authorization data deliberately kept out of the token that just
// proves who you are). ASP.NET Core's ClaimsPrincipal after OIDC sign-in is
// built from the ID token, so realm_access has to be pulled from the access
// token separately and mapped onto the flat ClaimTypes.Role claims that
// User.IsInRole()/[Authorize(Roles=..)] actually understand.
public static class RealmRoleClaimsMapper
{
    public static void AddRealmRoles(ClaimsIdentity identity, string? accessToken)
    {
        if (accessToken is null)
        {
            return;
        }

        string? realmAccess;
        try
        {
            realmAccess = new JsonWebTokenHandler().ReadJsonWebToken(accessToken)
                .Claims.FirstOrDefault(c => c.Type == "realm_access")?.Value;
        }
        catch (ArgumentException)
        {
            // Malformed/unexpected token shape: no roles rather than a 500 -
            // this is Keycloak's own token-endpoint response moments earlier
            // in the same call chain, not caller-supplied input, but staying
            // defensive here costs nothing.
            return;
        }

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
            identity.AddClaim(new Claim(ClaimTypes.Role, role.GetString()!));
        }
    }
}
