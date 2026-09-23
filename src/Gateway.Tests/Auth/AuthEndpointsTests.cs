using System.Net;
using System.Net.Http.Json;
using global::Gateway.Auth;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Gateway.Tests.Auth;

public sealed class AuthEndpointsTests(GatewayTestFactory factory) : IClassFixture<GatewayTestFactory>
{
    [Fact]
    public async Task GetUser_WithNoSessionCookie_ReturnsUnauthenticated()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/bff/user");
        var body = await response.Content.ReadFromJsonAsync<UserInfoResponse>();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldNotBeNull();
        body.IsAuthenticated.ShouldBeFalse();
        body.Username.ShouldBeNull();
        body.Roles.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetLogin_RedirectsTowardsThePublicIdentityProviderAddress()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/bff/login");

        // Discovery/token exchange stay internal (GatewayTestFactory points
        // Configuration at keycloak-internal.test); only the browser-facing
        // redirect gets rewritten to the public address - proves
        // KeycloakRedirectRewriter is actually wired into the real pipeline,
        // not just unit-tested in isolation. The redirect completing a real
        // login against Keycloak is verified live against docker compose
        // (see the phase-2 journal for PR-0023), not here.
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location.ShouldNotBeNull();
        response.Headers.Location!.ToString()
            .ShouldStartWith($"{GatewayTestFactory.PublicBaseUrl}/realms/micromart/protocol/openid-connect/auth");
    }

    [Fact]
    public async Task GetLogout_WithNoSession_StillRedirectsToThePublicIdentityProviderEndSession()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/bff/logout");

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location.ShouldNotBeNull();
        response.Headers.Location!.ToString()
            .ShouldStartWith($"{GatewayTestFactory.PublicBaseUrl}/realms/micromart/protocol/openid-connect/logout");
    }
}
