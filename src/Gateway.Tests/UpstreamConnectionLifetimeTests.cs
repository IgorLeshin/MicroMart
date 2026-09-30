using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Gateway.Tests;

// Kubernetes balances Gateway -> *-api per TCP connection (kube-proxy), so a
// pooled upstream connection that lives forever pins its traffic to whichever
// pod it first reached - replicas added by HPA received none (PR-0076,
// measured live under k6). These pin that YARP's upstream connections are
// recycled after Gateway:UpstreamConnectionLifetimeSeconds; the reuse case
// proves the recycling test can't pass for an unrelated reason (e.g. no
// keep-alive at all, which would also give a new connection per request).
public sealed class UpstreamConnectionLifetimeTests(GatewayTestFactory factory) : IClassFixture<GatewayTestFactory>
{
    [Fact]
    public async Task ConnectionOlderThanLifetime_IsReplacedByNewOne()
    {
        await using var downstream = await FakeDownstream.StartAsync();
        using var gateway = CreateGateway(downstream.Address, lifetimeSeconds: 1);
        using var client = gateway.CreateClient();

        await GetProductsAsync(client);
        await Task.Delay(TimeSpan.FromSeconds(2));
        await GetProductsAsync(client);

        downstream.ConnectionIds.Count.ShouldBe(2);
        downstream.ConnectionIds.Distinct().Count().ShouldBe(2);
    }

    [Fact]
    public async Task ConnectionWithinLifetime_IsReused()
    {
        await using var downstream = await FakeDownstream.StartAsync();
        using var gateway = CreateGateway(downstream.Address, lifetimeSeconds: 3600);
        using var client = gateway.CreateClient();

        await GetProductsAsync(client);
        await Task.Delay(TimeSpan.FromSeconds(2));
        await GetProductsAsync(client);

        downstream.ConnectionIds.Count.ShouldBe(2);
        downstream.ConnectionIds.Distinct().Count().ShouldBe(1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NonPositiveLifetime_Rejected(int lifetimeSeconds)
    {
        // Fail fast at startup: 0 would make SocketsHttpHandler open a new
        // connection for every request, not "disabled" as it might read.
        Should.Throw<ArgumentOutOfRangeException>(() => GatewayUpstreamConnections.ConfigureLifetime(lifetimeSeconds));
    }

    // Disposed by the caller: each derived factory owns its own host and
    // YARP connection pool.
    private WebApplicationFactory<Program> CreateGateway(string downstreamAddress, int lifetimeSeconds) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ReverseProxy:Clusters:catalog:Destinations:destination1:Address", downstreamAddress);
            builder.UseSetting("Gateway:UpstreamConnectionLifetimeSeconds", lifetimeSeconds.ToString());
        });

    private static async Task GetProductsAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/products");
        response.IsSuccessStatusCode.ShouldBeTrue();
    }
}
