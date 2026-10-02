using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Yarp.ReverseProxy.Configuration;

namespace Gateway.Tests;

public sealed class GatewayEndpointsTests(GatewayTestFactory factory) : IClassFixture<GatewayTestFactory>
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

        config.Routes.Count.ShouldBe(7);
        var catalogRoute = config.Routes.Single(r => r.RouteId == "catalog-route");
        catalogRoute.ClusterId.ShouldBe("catalog");
        catalogRoute.Match.Path.ShouldBe("/api/v1/{**catch-all}");

        config.Clusters.Count.ShouldBe(5);
        config.Clusters.ShouldContain(c => c.ClusterId == "catalog");
    }

    [Fact]
    public void ReverseProxyConfig_RoutesApiV1BasketToBasketCluster()
    {
        // basket-route must be matched ahead of catalog-route's catch-all
        // for /api/v1/basket/** - ASP.NET Core's endpoint routing picks the
        // more specific literal segment automatically (no explicit Order
        // needed), but this asserts the config itself states that intent.
        var configProvider = factory.Services.GetRequiredService<IProxyConfigProvider>();
        var config = configProvider.GetConfig();

        var basketRoute = config.Routes.Single(r => r.RouteId == "basket-route");
        basketRoute.ClusterId.ShouldBe("basket");
        basketRoute.Match.Path.ShouldBe("/api/v1/basket/{**catch-all}");

        config.Clusters.ShouldContain(c => c.ClusterId == "basket");
    }

    [Fact]
    public void ReverseProxyConfig_RoutesApiV1OrdersToOrderCluster()
    {
        // Same reasoning as the basket-route test above: order-route must be
        // matched ahead of catalog-route's catch-all for /api/v1/orders/**.
        var configProvider = factory.Services.GetRequiredService<IProxyConfigProvider>();
        var config = configProvider.GetConfig();

        var orderRoute = config.Routes.Single(r => r.RouteId == "order-route");
        orderRoute.ClusterId.ShouldBe("order");
        orderRoute.Match.Path.ShouldBe("/api/v1/orders/{**catch-all}");

        config.Clusters.ShouldContain(c => c.ClusterId == "order");
    }

    [Fact]
    public void ReverseProxyConfig_RoutesApiV1StockToInventoryCluster()
    {
        // Same reasoning as the basket/order-route tests above: inventory-route
        // must be matched ahead of catalog-route's catch-all for /api/v1/stock/**.
        var configProvider = factory.Services.GetRequiredService<IProxyConfigProvider>();
        var config = configProvider.GetConfig();

        var inventoryRoute = config.Routes.Single(r => r.RouteId == "inventory-route");
        inventoryRoute.ClusterId.ShouldBe("inventory");
        inventoryRoute.Match.Path.ShouldBe("/api/v1/stock/{**catch-all}");

        config.Clusters.ShouldContain(c => c.ClusterId == "inventory");
    }

    [Fact]
    public void ReverseProxyConfig_RoutesApiV1ReservationsToInventoryCluster()
    {
        // Phase 6 (inventory.openapi.yaml getReservation): without its own
        // route /api/v1/reservations/** would fall into catalog-route.
        var configProvider = factory.Services.GetRequiredService<IProxyConfigProvider>();
        var config = configProvider.GetConfig();

        var route = config.Routes.Single(r => r.RouteId == "inventory-reservations-route");
        route.ClusterId.ShouldBe("inventory");
        route.Match.Path.ShouldBe("/api/v1/reservations/{**catch-all}");
    }

    // Phase 6 (payment.openapi.yaml): Payment's two admin paths, each with
    // its own route - otherwise both would fall into catalog-route.
    [Theory]
    [InlineData("payment-route", "/api/v1/payments/{**catch-all}")]
    [InlineData("payment-fake-provider-route", "/api/v1/fake-provider/{**catch-all}")]
    public void ReverseProxyConfig_RoutesPaymentPathsToPaymentCluster(string routeId, string path)
    {
        var configProvider = factory.Services.GetRequiredService<IProxyConfigProvider>();
        var config = configProvider.GetConfig();

        var route = config.Routes.Single(r => r.RouteId == routeId);
        route.ClusterId.ShouldBe("payment");
        route.Match.Path.ShouldBe(path);
        config.Clusters.ShouldContain(c => c.ClusterId == "payment");
    }
}
