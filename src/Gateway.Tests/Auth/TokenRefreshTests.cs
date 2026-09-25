using System.Net.Http.Json;
using Gateway.Auth;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Shouldly;

namespace Gateway.Tests.Auth;

// Exercises the whole OnValidatePrincipal wiring in Program.cs end to end -
// TokenRefreshNeededTests/KeycloakTokenRefresherTests already cover their
// pure logic in isolation, this proves the pieces are actually connected the
// way Program.cs claims (found missing entirely in the Phase 2 closing
// review, PR-0037: a real session silently stopped working after the
// realm's 5-minute access-token lifespan).
public sealed class TokenRefreshTests(GatewayTestFactory factory) : IClassFixture<GatewayTestFactory>
{
    [Fact]
    public async Task Get_WithFreshToken_DoesNotCallTheTokenEndpoint()
    {
        await using var downstream = await FakeDownstream.StartAsync();
        await using var tokenEndpoint = await FakeTokenEndpoint.StartAsync();
        using var client = CreateClient(downstream.Address, tokenEndpoint.Address);

        await client.GetAsync($"/test-only/sign-in?expiresAt={Uri.EscapeDataString(FarFuture)}&refreshToken=some-refresh-token");
        var response = await client.GetAsync("/api/v1/products");

        response.IsSuccessStatusCode.ShouldBeTrue();
        downstream.LastAuthorizationHeader.ShouldBe($"Bearer {GatewayTestFactory.TestAccessToken}");
        tokenEndpoint.LastRequestBody.ShouldBeNull();
    }

    [Fact]
    public async Task Get_WithExpiredToken_RefreshesAndForwardsTheNewToken()
    {
        await using var downstream = await FakeDownstream.StartAsync();
        await using var tokenEndpoint = await FakeTokenEndpoint.StartAsync();
        tokenEndpoint.RespondWith = FakeTokenEndpoint.Success("refreshed-access-token", "refreshed-refresh-token", 300);
        using var client = CreateClient(downstream.Address, tokenEndpoint.Address);

        await client.GetAsync($"/test-only/sign-in?expiresAt={Uri.EscapeDataString(AlreadyExpired)}&refreshToken=old-refresh-token");
        var response = await client.GetAsync("/api/v1/products");

        response.IsSuccessStatusCode.ShouldBeTrue();
        downstream.LastAuthorizationHeader.ShouldBe("Bearer refreshed-access-token");
        tokenEndpoint.LastRequestBody.ShouldNotBeNull();
        tokenEndpoint.LastRequestBody.ShouldContain("refresh_token=old-refresh-token");
    }

    [Fact]
    public async Task Get_WithExpiredTokenAndSecondCallReusesRefreshedToken_DoesNotCallTheTokenEndpointAgain()
    {
        await using var downstream = await FakeDownstream.StartAsync();
        await using var tokenEndpoint = await FakeTokenEndpoint.StartAsync();
        // A far-future expiry on the refreshed token: the second call below
        // must not need another refresh - proves ShouldRenew actually
        // persisted the new expires_at into the ticket store, not just the
        // in-memory AuthenticationProperties of the first request.
        tokenEndpoint.RespondWith = context =>
        {
            tokenEndpoint.RespondWith = _ => throw new InvalidOperationException("Token endpoint called a second time.");
            return context.Response.WriteAsJsonAsync(new
            {
                access_token = "refreshed-access-token",
                refresh_token = "refreshed-refresh-token",
                expires_in = 3600,
            });
        };
        using var client = CreateClient(downstream.Address, tokenEndpoint.Address);

        await client.GetAsync($"/test-only/sign-in?expiresAt={Uri.EscapeDataString(AlreadyExpired)}&refreshToken=old-refresh-token");
        await client.GetAsync("/api/v1/products");
        var secondResponse = await client.GetAsync("/api/v1/products");

        secondResponse.IsSuccessStatusCode.ShouldBeTrue();
        downstream.LastAuthorizationHeader.ShouldBe("Bearer refreshed-access-token");
    }

    [Fact]
    public async Task Get_WhenRefreshFails_SignsOutAndTreatsTheCallerAsAnonymous()
    {
        await using var downstream = await FakeDownstream.StartAsync();
        await using var tokenEndpoint = await FakeTokenEndpoint.StartAsync();
        tokenEndpoint.RespondWith = FakeTokenEndpoint.Failure();
        using var client = CreateClient(downstream.Address, tokenEndpoint.Address);

        await client.GetAsync($"/test-only/sign-in?expiresAt={Uri.EscapeDataString(AlreadyExpired)}&refreshToken=dead-refresh-token");
        var response = await client.GetAsync("/api/v1/products");
        var userResponse = await client.GetFromJsonAsync<UserInfoResponse>("/bff/user");

        response.IsSuccessStatusCode.ShouldBeTrue();
        downstream.LastAuthorizationHeader.ShouldBeNull();
        userResponse.ShouldNotBeNull();
        userResponse.IsAuthenticated.ShouldBeFalse();
    }

    [Fact]
    public async Task Get_WithExpiredTokenAndNoRefreshToken_SignsOutWithoutCallingTheTokenEndpoint()
    {
        await using var downstream = await FakeDownstream.StartAsync();
        await using var tokenEndpoint = await FakeTokenEndpoint.StartAsync();
        using var client = CreateClient(downstream.Address, tokenEndpoint.Address);

        await client.GetAsync($"/test-only/sign-in?expiresAt={Uri.EscapeDataString(AlreadyExpired)}");
        var response = await client.GetAsync("/api/v1/products");

        response.IsSuccessStatusCode.ShouldBeTrue();
        downstream.LastAuthorizationHeader.ShouldBeNull();
        tokenEndpoint.LastRequestBody.ShouldBeNull();
    }

    private static string FarFuture => DateTimeOffset.UtcNow.AddHours(1).ToString("o");
    private static string AlreadyExpired => DateTimeOffset.UtcNow.AddMinutes(-1).ToString("o");

    private HttpClient CreateClient(string downstreamAddress, string tokenEndpointAddress) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ReverseProxy:Clusters:catalog:Destinations:destination1:Address", downstreamAddress);
            builder.ConfigureServices(services =>
            {
                services.PostConfigure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, options =>
                {
                    var configuration = new OpenIdConnectConfiguration
                    {
                        Issuer = $"{GatewayTestFactory.InternalBaseUrl}/realms/micromart",
                        TokenEndpoint = tokenEndpointAddress,
                    };
                    options.Configuration = configuration;
                    options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
                });
            });
        }).CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
}
