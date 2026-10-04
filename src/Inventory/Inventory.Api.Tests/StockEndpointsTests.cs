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

    [Fact]
    public async Task ListStock_WithoutToken_ReturnsUnauthorized()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync($"/api/v1/stock?productId={Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ListStock_WithCustomerToken_ReturnsForbidden()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("customer1", "customer"));

        var response = await client.GetAsync($"/api/v1/stock?productId={Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // A product without a level is absent from items - not a zero, not a 404.
    [Fact]
    public async Task ListStock_ReturnsOnlyProductsThatHaveALevel_EachOnce()
    {
        using var client = AdminClient();
        var withLevel = Guid.CreateVersion7();
        var withoutLevel = Guid.CreateVersion7();
        await client.PutAsJsonAsync($"/api/v1/stock/{withLevel}", new { quantity = 4 });

        var response = await client.GetAsync(
            $"/api/v1/stock?productId={withLevel}&productId={withoutLevel}&productId={withLevel}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var list = await response.Content.ReadFromJsonAsync<StockListDto>();
        list!.Items.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            s => s.ProductId.ShouldBe(withLevel),
            s => s.Quantity.ShouldBe(4));
    }

    [Fact]
    public async Task ListStock_WithHundredDistinctIds_IsAccepted()
    {
        using var client = AdminClient();

        var response = await client.GetAsync(ListUrl(NewIds(100)));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ListStock_WithHundredIdsRepeated_IsAcceptedBecauseRepeatsCountOnce()
    {
        using var client = AdminClient();
        var ids = NewIds(100);

        var response = await client.GetAsync(ListUrl(ids.Concat(ids)));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("/api/v1/stock")]
    [InlineData("/api/v1/stock?productId=")]
    [InlineData("/api/v1/stock?productId=not-a-guid")]
    [InlineData("/api/v1/stock?productId=01a0f208-75e9-7efa-9d0a-ff897cc539e8&productId=x")]
    public async Task ListStock_WithMissingOrMalformedProductId_ReturnsValidationProblem(string url)
    {
        using var client = AdminClient();

        var response = await client.GetAsync(url);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDto>();
        problem!.Errors.ShouldContainKey("productId");
    }

    [Fact]
    public async Task ListStock_WithMoreThanHundredDistinctIds_ReturnsValidationProblem()
    {
        using var client = AdminClient();

        var response = await client.GetAsync(ListUrl(NewIds(101)));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDto>();
        problem!.Errors.ShouldContainKey("productId");
    }

    private HttpClient AdminClient()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("admin1", "admin"));
        return client;
    }

    private static List<string> NewIds(int count) =>
        Enumerable.Range(0, count).Select(_ => Guid.CreateVersion7().ToString()).ToList();

    private static string ListUrl(IEnumerable<string> ids) =>
        "/api/v1/stock?" + string.Join("&", ids.Select(id => $"productId={id}"));

    private sealed record ValidationProblemDto(Dictionary<string, string[]> Errors);

    private sealed record StockListDto(IReadOnlyList<StockResponseDto> Items);

    private sealed record StockResponseDto(Guid ProductId, int Quantity, DateTimeOffset UpdatedAt);

    private sealed record ProblemDto(string Code);
}
