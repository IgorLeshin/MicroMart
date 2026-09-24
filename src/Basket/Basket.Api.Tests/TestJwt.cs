using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Basket.Api.Tests;

// Mints tokens signed with a key only this test process knows, for
// BasketApiFactory's JwtBearer handler to validate - exercises Basket's own
// authorization wiring (issuer/signature check, sub -> CallerId), not
// Keycloak's real token issuance (same approach as Catalog.Api.Tests/TestJwt.cs).
public static class TestJwt
{
    public const string Issuer = "http://test-issuer.invalid/realms/micromart";

    public static readonly SymmetricSecurityKey SigningKey =
        new(System.Text.Encoding.UTF8.GetBytes("test-signing-key-at-least-32-bytes-long"));

    public static string CreateAccessToken(Guid userId)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Subject = new ClaimsIdentity([new Claim("sub", userId.ToString())]),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
