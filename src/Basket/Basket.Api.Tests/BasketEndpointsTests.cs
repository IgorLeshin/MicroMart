using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Basket.Infrastructure;

namespace Basket.Api.Tests;

public sealed class BasketEndpointsTests(BasketApiFactory factory) : IClassFixture<BasketApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task GetBasket_WithoutToken_ReturnsUnauthorized()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/v1/basket");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetBasket_ForNewUser_ReturnsEmptyBasket()
    {
        using var client = AuthenticatedClient();

        var response = await client.GetAsync("/api/v1/basket");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var basket = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        basket.GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task AddItem_ThenGetBasket_ShowsIt()
    {
        using var client = AuthenticatedClient();
        var productId = Guid.CreateVersion7();

        var addResponse = await client.PostAsJsonAsync("/api/v1/basket/items", new { productId, quantity = 2 });

        addResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var added = await addResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        added.GetProperty("items")[0].GetProperty("productId").GetGuid().ShouldBe(productId);
        added.GetProperty("items")[0].GetProperty("quantity").GetInt32().ShouldBe(2);

        var getResponse = await client.GetAsync("/api/v1/basket");
        var basket = await getResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        basket.GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task AddItem_TwiceForSameProduct_IncreasesQuantityInsteadOfDuplicating()
    {
        using var client = AuthenticatedClient();
        var productId = Guid.CreateVersion7();
        await client.PostAsJsonAsync("/api/v1/basket/items", new { productId, quantity = 2 });

        var response = await client.PostAsJsonAsync("/api/v1/basket/items", new { productId, quantity = 3 });

        var basket = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        basket.GetProperty("items").GetArrayLength().ShouldBe(1);
        basket.GetProperty("items")[0].GetProperty("quantity").GetInt32().ShouldBe(5);
    }

    [Fact]
    public async Task AddItem_WithQuantityOutOfRange_ReturnsValidationProblem()
    {
        using var client = AuthenticatedClient();

        var response = await client.PostAsJsonAsync("/api/v1/basket/items", new { productId = Guid.CreateVersion7(), quantity = 0 });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AddItem_WhenCombinedQuantityWouldExceedMax_ReturnsValidationProblemWithCode()
    {
        using var client = AuthenticatedClient();
        var productId = Guid.CreateVersion7();
        await client.PostAsJsonAsync("/api/v1/basket/items", new { productId, quantity = 99 });

        var response = await client.PostAsJsonAsync("/api/v1/basket/items", new { productId, quantity = 2 });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        problem.GetProperty("code").GetString().ShouldBe("basket.item.quantity_exceeded");
    }

    [Fact]
    public async Task SetItemQuantity_WithExistingItem_UpdatesIt()
    {
        using var client = AuthenticatedClient();
        var productId = Guid.CreateVersion7();
        await client.PostAsJsonAsync("/api/v1/basket/items", new { productId, quantity = 1 });

        var response = await client.PutAsJsonAsync($"/api/v1/basket/items/{productId}", new { quantity = 9 });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var basket = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        basket.GetProperty("items")[0].GetProperty("quantity").GetInt32().ShouldBe(9);
    }

    [Fact]
    public async Task SetItemQuantity_WithUnknownProduct_ReturnsNotFoundProblemWithCode()
    {
        using var client = AuthenticatedClient();

        var response = await client.PutAsJsonAsync($"/api/v1/basket/items/{Guid.CreateVersion7()}", new { quantity = 1 });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        problem.GetProperty("code").GetString().ShouldBe("basket.item.not_found");
    }

    [Fact]
    public async Task RemoveItem_WithExistingItem_RemovesItAndReturnsBasket()
    {
        using var client = AuthenticatedClient();
        var productId = Guid.CreateVersion7();
        await client.PostAsJsonAsync("/api/v1/basket/items", new { productId, quantity = 1 });

        var response = await client.DeleteAsync($"/api/v1/basket/items/{productId}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var basket = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        basket.GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task RemoveItem_WithUnknownProduct_ReturnsNotFound()
    {
        using var client = AuthenticatedClient();

        var response = await client.DeleteAsync($"/api/v1/basket/items/{Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // Phase 2 exit criterion (02-roadmap.md): "another user's basket cannot
    // be read" - a basket is addressed only by the caller's own JWT `sub`, so
    // there's no basket-id endpoint for user B to even attempt to use; this
    // proves the isolation holds for two distinct real callers, not just "no
    // such route exists".
    [Fact]
    public async Task GetBasket_ForDifferentUsers_ReturnsIndependentBaskets()
    {
        using var clientA = AuthenticatedClient();
        using var clientB = AuthenticatedClient();
        var productId = Guid.CreateVersion7();
        await clientA.PostAsJsonAsync("/api/v1/basket/items", new { productId, quantity = 4 });

        var responseB = await clientB.GetAsync("/api/v1/basket");

        var basketB = await responseB.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        basketB.GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task AddItem_WithProductKnownToCatalog_EnrichesItWithNameAndPrice()
    {
        using var client = AuthenticatedClient();
        var productId = Guid.CreateVersion7();
        factory.CatalogClient.Seed(new CatalogProductSummary(productId, "Mug", 9.99m, "EUR", IsVisible: true));

        var response = await client.PostAsJsonAsync("/api/v1/basket/items", new { productId, quantity = 1 });

        var item = (await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("items")[0];
        item.GetProperty("productName").GetString().ShouldBe("Mug");
        item.GetProperty("unitPrice").GetProperty("amount").GetString().ShouldBe("9.99");
        item.GetProperty("unitPrice").GetProperty("currency").GetString().ShouldBe("EUR");
        item.GetProperty("isAvailable").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task GetBasket_WithProductCatalogNoLongerKnowsAbout_ReportsItUnavailable()
    {
        using var client = AuthenticatedClient();
        var productId = Guid.CreateVersion7();
        // Deliberately not seeded into factory.CatalogClient - simulates a
        // product that was hidden or no longer exists (FR-BSK-05).
        await client.PostAsJsonAsync("/api/v1/basket/items", new { productId, quantity = 1 });

        var response = await client.GetAsync("/api/v1/basket");

        var item = (await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("items")[0];
        item.GetProperty("isAvailable").GetBoolean().ShouldBeFalse();
        item.GetProperty("productName").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task ClearBasket_WithItems_EmptiesItAndReturnsNoContent()
    {
        using var client = AuthenticatedClient();
        await client.PostAsJsonAsync("/api/v1/basket/items", new { productId = Guid.CreateVersion7(), quantity = 1 });

        var response = await client.DeleteAsync("/api/v1/basket");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var getResponse = await client.GetAsync("/api/v1/basket");
        var basket = await getResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        basket.GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task ClearBasket_ForANeverTouchedBasket_ReturnsNoContent()
    {
        using var client = AuthenticatedClient();

        var response = await client.DeleteAsync("/api/v1/basket");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private HttpClient AuthenticatedClient(Guid? userId = null)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken(userId ?? Guid.CreateVersion7()));
        return client;
    }
}
