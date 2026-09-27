using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Inventory.Api.Tests;

// Mints tokens signed with a key only this test process knows, for
// InventoryApiFactory's JwtBearer handler to validate - exercises Inventory's
// own authorization wiring (issuer/signature check, realm_access -> role
// mapping, the AdminOnly policy), not Keycloak's real token issuance, same
// approach as Catalog.Api.Tests/Order.Api.Tests's TestJwt.
public static class TestJwt
{
    public const string Issuer = "http://test-issuer.invalid/realms/micromart";

    public static readonly SymmetricSecurityKey SigningKey =
        new(System.Text.Encoding.UTF8.GetBytes("test-signing-key-at-least-32-bytes-long"));

    public static string CreateAccessToken(string username, params string[] roles)
    {
        var realmAccess = $$"""{"roles":[{{string.Join(",", roles.Select(r => $"\"{r}\""))}}]}""";
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Subject = new ClaimsIdentity(
            [
                new Claim("preferred_username", username),
                new Claim("realm_access", realmAccess, JsonClaimValueTypes.Json),
            ]),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
