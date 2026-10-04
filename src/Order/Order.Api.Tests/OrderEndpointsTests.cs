using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Order.Application;

namespace Order.Api.Tests;

public sealed class OrderEndpointsTests(OrderApiFactory factory) : IClassFixture<OrderApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task CreateOrder_WithoutToken_ReturnsUnauthorized()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsync("/api/v1/orders", content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CreateOrder_WithoutIdempotencyKeyHeader_ReturnsValidationProblem()
    {
        using var client = AuthenticatedClient(out _);

        var response = await client.PostAsync("/api/v1/orders", content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateOrder_WithEmptyBasket_ReturnsBusinessRuleProblem()
    {
        using var client = AuthenticatedClient(out _);
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.CreateVersion7().ToString());

        var response = await client.PostAsync("/api/v1/orders", content: null);

        response.StatusCode.ShouldBe((HttpStatusCode)422);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        problem.GetProperty("code").GetString().ShouldBe("order.basket.empty");
    }

    [Fact]
    public async Task CreateOrder_WithAnItemCatalogNoLongerKnowsAbout_ReturnsBusinessRuleProblem()
    {
        using var client = AuthenticatedClient(out var bearerToken);
        factory.BasketClient.SeedBasket(bearerToken, new BasketLine(Guid.CreateVersion7(), 1));
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.CreateVersion7().ToString());

        var response = await client.PostAsync("/api/v1/orders", content: null);

        response.StatusCode.ShouldBe((HttpStatusCode)422);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        problem.GetProperty("code").GetString().ShouldBe("order.item.unavailable");
    }

    [Fact]
    public async Task CreateOrder_WhenBasketIsUnavailable_ReturnsServiceUnavailable()
    {
        using var client = AuthenticatedClient(out var bearerToken);
        factory.BasketClient.SeedUnavailable(bearerToken);
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.CreateVersion7().ToString());

        var response = await client.PostAsync("/api/v1/orders", content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        problem.GetProperty("code").GetString().ShouldBe("order.dependency.unavailable");
    }

    [Fact]
    public async Task CreateOrder_WhenCatalogIsUnavailable_ReturnsServiceUnavailable_WithoutCreatingAnOrder()
    {
        using var client = AuthenticatedClient(out var bearerToken);
        var productId = Guid.CreateVersion7();
        factory.BasketClient.SeedBasket(bearerToken, new BasketLine(productId, 1));
        factory.CatalogClient.SeedUnavailable(productId);
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.CreateVersion7().ToString());

        var response = await client.PostAsync("/api/v1/orders", content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        problem.GetProperty("code").GetString().ShouldBe("order.dependency.unavailable");

        // docs/04: fail closed, don't create an order on incomplete data -
        // no order was persisted and the basket was never cleared.
        var listResponse = await client.GetAsync("/api/v1/orders");
        var page = await listResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        page.GetProperty("items").GetArrayLength().ShouldBe(0);
        factory.BasketClient.WasCleared(bearerToken).ShouldBeFalse();
    }

    [Fact]
    public async Task CreateOrder_WithAvailableItems_CreatesOrderAndClearsBasket()
    {
        using var client = AuthenticatedClient(out var bearerToken);
        var productId = Guid.CreateVersion7();
        factory.BasketClient.SeedBasket(bearerToken, new BasketLine(productId, 2));
        factory.CatalogClient.Seed(new CatalogProductSummary(productId, "Mug", 9.99m, "EUR", IsVisible: true));
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.CreateVersion7().ToString());

        var response = await client.PostAsync("/api/v1/orders", content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var order = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        order.GetProperty("status").GetString().ShouldBe("Created");
        order.GetProperty("items")[0].GetProperty("productName").GetString().ShouldBe("Mug");
        order.GetProperty("items")[0].GetProperty("quantity").GetInt32().ShouldBe(2);
        order.GetProperty("totalAmount").GetProperty("amount").GetString().ShouldBe("19.98");
        response.Headers.Location.ShouldNotBeNull();
        factory.BasketClient.WasCleared(bearerToken).ShouldBeTrue();
    }

    [Fact]
    public async Task CreateOrder_WithAReusedIdempotencyKey_ReturnsTheSameOrderInsteadOfCreatingAnother()
    {
        using var client = AuthenticatedClient(out var bearerToken);
        var productId = Guid.CreateVersion7();
        factory.CatalogClient.Seed(new CatalogProductSummary(productId, "Mug", 9.99m, "EUR", IsVisible: true));
        var idempotencyKey = Guid.CreateVersion7().ToString();
        client.DefaultRequestHeaders.Add("Idempotency-Key", idempotencyKey);
        factory.BasketClient.SeedBasket(bearerToken, new BasketLine(productId, 1));

        var firstResponse = await client.PostAsync("/api/v1/orders", content: null);
        var firstOrder = await firstResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);

        // A second basket for the same user - if this were treated as a new
        // order, the replay would fail (empty basket) or produce a different
        // order id. Neither should happen (FR-ORD-04).
        var secondResponse = await client.PostAsync("/api/v1/orders", content: null);

        secondResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
        var secondOrder = await secondResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        secondOrder.GetProperty("id").GetGuid().ShouldBe(firstOrder.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task ListOrders_ReturnsOnlyTheCallersOwnOrders()
    {
        using var clientA = AuthenticatedClient(out var bearerTokenA);
        using var clientB = AuthenticatedClient(out _);
        var productId = Guid.CreateVersion7();
        factory.CatalogClient.Seed(new CatalogProductSummary(productId, "Mug", 9.99m, "EUR", IsVisible: true));
        factory.BasketClient.SeedBasket(bearerTokenA, new BasketLine(productId, 1));
        clientA.DefaultRequestHeaders.Add("Idempotency-Key", Guid.CreateVersion7().ToString());
        await clientA.PostAsync("/api/v1/orders", content: null);

        var response = await clientB.GetAsync("/api/v1/orders");

        var page = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        page.GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task GetOrderById_ForACallerOwnOrder_ReturnsIt()
    {
        using var client = AuthenticatedClient(out var bearerToken);
        var productId = Guid.CreateVersion7();
        factory.CatalogClient.Seed(new CatalogProductSummary(productId, "Mug", 9.99m, "EUR", IsVisible: true));
        factory.BasketClient.SeedBasket(bearerToken, new BasketLine(productId, 1));
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.CreateVersion7().ToString());
        var createResponse = await client.PostAsync("/api/v1/orders", content: null);
        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var orderId = created.GetProperty("id").GetGuid();

        var response = await client.GetAsync($"/api/v1/orders/{orderId}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetOrderById_ForAnotherUsersOrder_ReturnsNotFound()
    {
        using var owner = AuthenticatedClient(out var ownerToken);
        var productId = Guid.CreateVersion7();
        factory.CatalogClient.Seed(new CatalogProductSummary(productId, "Mug", 9.99m, "EUR", IsVisible: true));
        factory.BasketClient.SeedBasket(ownerToken, new BasketLine(productId, 1));
        owner.DefaultRequestHeaders.Add("Idempotency-Key", Guid.CreateVersion7().ToString());
        var createResponse = await owner.PostAsync("/api/v1/orders", content: null);
        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var orderId = created.GetProperty("id").GetGuid();

        using var stranger = AuthenticatedClient(out _);
        var response = await stranger.GetAsync($"/api/v1/orders/{orderId}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ListOrders_WithNonNumericPage_ReturnsValidationProblem()
    {
        using var client = AuthenticatedClient(out _);

        var response = await client.GetAsync("/api/v1/orders?page=abc");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ListOrders_AllScope_ForACustomer_ReturnsForbidden()
    {
        using var client = AuthenticatedClient(out _);

        var response = await client.GetAsync("/api/v1/orders?scope=all");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ListOrders_AllScope_ForAnAdmin_IncludesOtherUsersOrders()
    {
        var orderId = await PlaceOrderAsCustomer();
        using var admin = AuthenticatedClient(out _, roles: "admin");

        var response = await admin.GetAsync("/api/v1/orders?scope=all&status=Created&pageSize=100");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        page.GetProperty("items").EnumerateArray().Select(o => o.GetProperty("id").GetGuid()).ShouldContain(orderId);
    }

    [Fact]
    public async Task ListOrders_WithAStatusTheOrdersAreNotIn_ReturnsNone()
    {
        using var client = AuthenticatedClient(out var bearerToken);
        await PlaceOrder(client, bearerToken);

        var response = await client.GetAsync("/api/v1/orders?status=Paid");

        var page = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        page.GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Theory]
    [InlineData("scope=everyone")]
    [InlineData("status=Shipped")]
    [InlineData("status=0")]
    [InlineData("scope=ALL")]
    [InlineData("scope=")]
    [InlineData("scope=mine&scope=all")]
    [InlineData("status=paid")]
    [InlineData("status=")]
    [InlineData("status=Paid,Created")]
    public async Task ListOrders_WithAnUnknownScopeOrStatus_ReturnsValidationProblem(string queryString)
    {
        using var client = AuthenticatedClient(out _);

        var response = await client.GetAsync($"/api/v1/orders?{queryString}");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ListOrders_AllScope_WithAWronglyCasedAdminRole_ReturnsForbidden()
    {
        using var client = AuthenticatedClient(out _, roles: "Admin");

        var response = await client.GetAsync("/api/v1/orders?scope=all");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ListOrders_DefaultScope_ForAnAdmin_ReturnsOnlyTheirOwnOrders()
    {
        await PlaceOrderAsCustomer();
        using var admin = AuthenticatedClient(out var adminToken, roles: "admin");
        var ownOrderId = await PlaceOrder(admin, adminToken);

        var response = await admin.GetAsync("/api/v1/orders");

        var page = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        page.GetProperty("items").EnumerateArray().Select(o => o.GetProperty("id").GetGuid()).ShouldBe([ownOrderId]);
    }

    [Fact]
    public async Task GetOrderById_ForAnAdmin_WithAnUnknownId_ReturnsNotFound()
    {
        using var admin = AuthenticatedClient(out _, roles: "admin");

        var response = await admin.GetAsync($"/api/v1/orders/{Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetOrderById_ForAnAdmin_ReturnsAnotherUsersOrder()
    {
        var orderId = await PlaceOrderAsCustomer();
        using var admin = AuthenticatedClient(out _, roles: "admin");

        var response = await admin.GetAsync($"/api/v1/orders/{orderId}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task<Guid> PlaceOrderAsCustomer()
    {
        using var customer = AuthenticatedClient(out var bearerToken);
        return await PlaceOrder(customer, bearerToken);
    }

    private async Task<Guid> PlaceOrder(HttpClient client, string bearerToken)
    {
        var productId = Guid.CreateVersion7();
        factory.CatalogClient.Seed(new CatalogProductSummary(productId, "Mug", 9.99m, "EUR", IsVisible: true));
        factory.BasketClient.SeedBasket(bearerToken, new BasketLine(productId, 1));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/orders");
        request.Headers.Add("Idempotency-Key", Guid.CreateVersion7().ToString());
        var response = await client.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        return created.GetProperty("id").GetGuid();
    }

    private HttpClient AuthenticatedClient(out string bearerToken, Guid? userId = null, params string[] roles)
    {
        var token = TestJwt.CreateAccessToken(userId ?? Guid.CreateVersion7(), roles);
        bearerToken = $"Bearer {token}";
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }
}
