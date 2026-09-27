using System.Net;
using System.Net.Http.Json;

namespace Inventory.Api.Tests;

public sealed class StockEndpointsTests(InventoryApiFactory factory) : IClassFixture<InventoryApiFactory>
{
    [Fact]
    public async Task GetStock_WithoutToken_ReturnsUnauthorized()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync($"/api/v1/stock/{Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetStock_WithCustomerToken_ReturnsForbidden()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("customer1", "customer"));

        var response = await client.GetAsync($"/api/v1/stock/{Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetStock_WithUnknownProductId_ReturnsNotFoundProblemWithCode()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("admin1", "admin"));

        var response = await client.GetAsync($"/api/v1/stock/{Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDto>();
        problem!.Code.ShouldBe("inventory.stock.not_found");
    }

    [Fact]
    public async Task SetStock_WithAdminTokenAndValidBody_CreatesAndReturnsStock()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("admin1", "admin"));
        var productId = Guid.CreateVersion7();

        var response = await client.PutAsJsonAsync($"/api/v1/stock/{productId}", new { quantity = 10 });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var stock = await response.Content.ReadFromJsonAsync<StockResponseDto>();
        stock!.ProductId.ShouldBe(productId);
        stock.Quantity.ShouldBe(10);
    }

    [Fact]
    public async Task SetStock_ThenGetStock_ReturnsTheSetQuantity()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("admin1", "admin"));
        var productId = Guid.CreateVersion7();
        await client.PutAsJsonAsync($"/api/v1/stock/{productId}", new { quantity = 42 });

        var response = await client.GetAsync($"/api/v1/stock/{productId}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var stock = await response.Content.ReadFromJsonAsync<StockResponseDto>();
        stock!.Quantity.ShouldBe(42);
    }

    [Fact]
    public async Task SetStock_CalledTwice_OverwritesTheAbsoluteQuantity()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("admin1", "admin"));
        var productId = Guid.CreateVersion7();
        await client.PutAsJsonAsync($"/api/v1/stock/{productId}", new { quantity = 10 });

        var response = await client.PutAsJsonAsync($"/api/v1/stock/{productId}", new { quantity = 3 });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var stock = await response.Content.ReadFromJsonAsync<StockResponseDto>();
        stock!.Quantity.ShouldBe(3);
    }

    [Fact]
    public async Task SetStock_WithNegativeQuantity_ReturnsValidationProblem()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("admin1", "admin"));

        var response = await client.PutAsJsonAsync($"/api/v1/stock/{Guid.CreateVersion7()}", new { quantity = -1 });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SetStock_WithoutAdminRole_ReturnsForbidden()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("customer1", "customer"));

        var response = await client.PutAsJsonAsync($"/api/v1/stock/{Guid.CreateVersion7()}", new { quantity = 1 });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private sealed record StockResponseDto(Guid ProductId, int Quantity, DateTimeOffset UpdatedAt);

    private sealed record ProblemDto(string Code);
}
