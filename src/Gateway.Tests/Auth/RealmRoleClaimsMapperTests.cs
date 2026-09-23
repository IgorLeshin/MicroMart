using System.Security.Claims;
using System.Text;
using System.Text.Json;
using global::Gateway.Auth;

namespace Gateway.Tests.Auth;

public sealed class RealmRoleClaimsMapperTests
{
    [Fact]
    public void AddRealmRoles_WithNullAccessToken_AddsNoRoles()
    {
        var identity = new ClaimsIdentity();

        RealmRoleClaimsMapper.AddRealmRoles(identity, accessToken: null);

        identity.Claims.ShouldBeEmpty();
    }

    [Fact]
    public void AddRealmRoles_WithNoRealmAccessClaim_AddsNoRoles()
    {
        var identity = new ClaimsIdentity();
        var accessToken = CreateFakeAccessToken("""{"sub":"someone"}""");

        RealmRoleClaimsMapper.AddRealmRoles(identity, accessToken);

        identity.Claims.ShouldBeEmpty();
    }

    [Fact]
    public void AddRealmRoles_WithRealmAccessRoles_AddsRoleClaims()
    {
        var identity = new ClaimsIdentity();
        var accessToken = CreateFakeAccessToken("""{"realm_access":{"roles":["customer","admin"]}}""");

        RealmRoleClaimsMapper.AddRealmRoles(identity, accessToken);

        identity.Claims
            .Where(c => c.Type == ClaimTypes.Role)
            .Select(c => c.Value)
            .ShouldBe(["customer", "admin"], ignoreOrder: true);
    }

    [Fact]
    public void AddRealmRoles_WithMalformedAccessToken_AddsNoRolesAndDoesNotThrow()
    {
        var identity = new ClaimsIdentity();

        Should.NotThrow(() => RealmRoleClaimsMapper.AddRealmRoles(identity, accessToken: "not-a-jwt"));

        identity.Claims.ShouldBeEmpty();
    }

    // JsonWebTokenHandler.ReadJsonWebToken only parses the three dot-separated
    // segments as base64url + JSON - it never checks the signature - so a
    // "none"-alg, unsigned token is enough to exercise the real parsing path
    // without needing a real Keycloak-issued token or a signing key.
    private static string CreateFakeAccessToken(string payloadJson)
    {
        var header = Base64UrlEncode("""{"alg":"none","typ":"JWT"}""");
        var payload = Base64UrlEncode(payloadJson);
        return $"{header}.{payload}.";
    }

    private static string Base64UrlEncode(string json) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
