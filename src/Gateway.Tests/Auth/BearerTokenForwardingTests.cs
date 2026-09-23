using Microsoft.AspNetCore.Mvc.Testing;

namespace Gateway.Tests.Auth;

public sealed class BearerTokenForwardingTests(GatewayTestFactory factory) : IClassFixture<GatewayTestFactory>
{
    [Fact]
    public async Task Get_ToApiV1_WhenAuthenticated_ForwardsTheRealAccessToken()
    {
        await using var downstream = await FakeDownstream.StartAsync();
        using var client = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("ReverseProxy:Clusters:catalog:Destinations:destination1:Address", downstream.Address))
            .CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

        // Establishes a real session through the actual cookie handler (see
        // GatewayTestFactory.TestSignInStartupFilter) - not a hand-rolled
        // header - so this exercises the same GetTokenAsync("access_token")
        // path a real login leaves behind.
        await client.GetAsync("/test-only/sign-in");

        var response = await client.GetAsync("/api/v1/products");

        response.IsSuccessStatusCode.ShouldBeTrue();
        downstream.LastAuthorizationHeader.ShouldBe($"Bearer {GatewayTestFactory.TestAccessToken}");
    }

    [Fact]
    public async Task Get_ToApiV1_WhenAnonymous_ForwardsNoAuthorizationHeader()
    {
        await using var downstream = await FakeDownstream.StartAsync();
        using var client = CreateClientPointingAt(downstream.Address);

        var response = await client.GetAsync("/api/v1/products");

        // Without this, a broken proxy path (bad route, wrong destination)
        // would leave LastAuthorizationHeader at its unset default (null)
        // and this test would pass for the wrong reason - it needs to prove
        // the request actually reached FakeDownstream, not just that no
        // header was recorded.
        response.IsSuccessStatusCode.ShouldBeTrue();
        downstream.LastAuthorizationHeader.ShouldBeNull();
    }

    [Fact]
    public async Task Get_ToApiV1_WithClientSuppliedAuthorizationHeader_StripsIt()
    {
        // ADR-0014: Gateway is the sole authority over the downstream
        // Authorization header - a caller cannot smuggle their own bearer
        // token through, even one that merely looks plausible.
        await using var downstream = await FakeDownstream.StartAsync();
        using var client = CreateClientPointingAt(downstream.Address);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/products");
        request.Headers.Add("Authorization", "Bearer client-supplied-token");

        var response = await client.SendAsync(request);

        response.IsSuccessStatusCode.ShouldBeTrue();
        downstream.LastAuthorizationHeader.ShouldBeNull();
    }

    private HttpClient CreateClientPointingAt(string destinationAddress) =>
        factory.WithWebHostBuilder(builder =>
            builder.UseSetting("ReverseProxy:Clusters:catalog:Destinations:destination1:Address", destinationAddress))
            .CreateClient();
}
