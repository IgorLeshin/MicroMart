using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Order.Api.Tests;

// Mints tokens signed with a key only this test process knows, for
// OrderApiFactory's JwtBearer handler to validate - exercises Order's own
// authorization wiring, not Keycloak's real token issuance (same approach as
// Basket.Api.Tests/Catalog.Api.Tests's TestJwt).
public static class TestJwt
{
    public const string Issuer = "http://test-issuer.invalid/realms/micromart";

    public static readonly SymmetricSecurityKey SigningKey =
        new(System.Text.Encoding.UTF8.GetBytes("test-signing-key-at-least-32-bytes-long"));

    // roles go into realm_access.roles, the way Keycloak issues them.
    public static string CreateAccessToken(Guid userId, params string[] roles)
    {
        var realmAccess = $$"""{"roles":[{{string.Join(",", roles.Select(r => $"\"{r}\""))}}]}""";
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", userId.ToString()),
                new Claim("realm_access", realmAccess, JsonClaimValueTypes.Json),
            ]),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
