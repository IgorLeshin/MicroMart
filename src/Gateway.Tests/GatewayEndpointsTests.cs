using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Yarp.ReverseProxy.Configuration;

namespace Gateway.Tests;

public sealed class GatewayEndpointsTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task GetHealthLive_ReturnsOk()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/health/live");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetHealthReady_ReturnsOk()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/health/ready");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public void ReverseProxyConfig_RoutesApiV1ToCatalogCluster()
    {
        // Regression guard for the routing config itself (appsettings.json) -
        // a typo'd path/cluster id here would otherwise only surface once
        // something tries to call the gateway and gets a 404.
        var configProvider = factory.Services.GetRequiredService<IProxyConfigProvider>();
        var config = configProvider.GetConfig();

        config.Routes.Count.ShouldBe(1);
        config.Routes[0].ClusterId.ShouldBe("catalog");
        config.Routes[0].Match.Path.ShouldBe("/api/v1/{**catch-all}");

        config.Clusters.Count.ShouldBe(1);
        config.Clusters[0].ClusterId.ShouldBe("catalog");
    }
}
