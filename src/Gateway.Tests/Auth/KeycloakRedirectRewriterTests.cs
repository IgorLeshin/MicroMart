using global::Gateway.Auth;

namespace Gateway.Tests.Auth;

public sealed class KeycloakRedirectRewriterTests
{
    [Fact]
    public void ToPublicUrl_WithMatchingPrefix_SwapsOnlyTheBaseUrl()
    {
        var result = KeycloakRedirectRewriter.ToPublicUrl(
            issuerAddress: "http://keycloak:8080/realms/micromart/protocol/openid-connect/auth?client_id=gateway-bff",
            internalBaseUrl: "http://keycloak:8080",
            publicBaseUrl: "http://localhost:8081");

        result.ShouldBe("http://localhost:8081/realms/micromart/protocol/openid-connect/auth?client_id=gateway-bff");
    }

    [Fact]
    public void ToPublicUrl_WithNonMatchingPrefix_Throws()
    {
        Should.Throw<InvalidOperationException>(() =>
            KeycloakRedirectRewriter.ToPublicUrl(
                issuerAddress: "http://someone-else:8080/realms/micromart/protocol/openid-connect/auth",
                internalBaseUrl: "http://keycloak:8080",
                publicBaseUrl: "http://localhost:8081"));
    }
}
