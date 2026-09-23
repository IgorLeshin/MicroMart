using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Catalog.Domain;
using Catalog.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Catalog.Api.Tests;

public sealed class CatalogEndpointsTests(CatalogApiFactory factory) : IClassFixture<CatalogApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task GetProducts_FilteredByCategory_ReturnsOnlyThatCategorysProducts()
    {
        var category = await SeedAsync(c => Category.Create("Endpoint Mugs " + Guid.CreateVersion7()));
        await SeedProductAsync("Mug", 9.99m, category.Id);

        using var client = factory.CreateClient();
        var response = await client.GetAsync($"/api/v1/products?categoryId={category.Id}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        page.GetProperty("total").GetInt32().ShouldBe(1);
        var item = page.GetProperty("items")[0];
        item.GetProperty("name").GetString().ShouldBe("Mug");
        item.GetProperty("price").GetProperty("amount").GetString().ShouldBe("9.99");
        item.GetProperty("price").GetProperty("currency").GetString().ShouldBe("EUR");
    }

    [Fact]
    public async Task GetProducts_WithPageSizeAboveLimit_ReturnsValidationProblem()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/v1/products?pageSize=101");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [Fact]
    public async Task GetProducts_WithNonNumericPage_ReturnsValidationProblemInsteadOfDefaulting()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/v1/products?page=abc");

        // Regression guard: int?/Guid? Minimal API parameters silently bind to null
        // on a parse failure, which would otherwise fall back to page=1 (200 OK)
        // instead of rejecting the malformed request.
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetProducts_WithMalformedCategoryId_ReturnsValidationProblemInsteadOfIgnoringFilter()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/v1/products?categoryId=not-a-guid");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetProducts_WithPageBeyondMaxPage_ReturnsValidationProblemInsteadOf500()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/v1/products?page=2000000000&pageSize=100");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetProductById_WithUnknownId_ReturnsNotFoundProblemWithCode()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync($"/api/v1/products/{Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        problem.GetProperty("code").GetString().ShouldBe("catalog.product.not_found");
        problem.TryGetProperty("traceId", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task HideProduct_WithoutToken_ReturnsUnauthorized()
    {
        var category = await SeedAsync(c => Category.Create("Endpoint Mugs " + Guid.CreateVersion7()));
        var productId = await SeedProductAsync("Mug", 9.99m, category.Id);

        using var client = factory.CreateClient();
        var response = await client.PostAsync($"/api/v1/products/{productId}/hide", content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task HideProduct_WithCustomerToken_ReturnsForbidden()
    {
        var category = await SeedAsync(c => Category.Create("Endpoint Mugs " + Guid.CreateVersion7()));
        var productId = await SeedProductAsync("Mug", 9.99m, category.Id);

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("customer1", "customer"));
        var response = await client.PostAsync($"/api/v1/products/{productId}/hide", content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task HideProduct_WithAdminToken_HidesItAndExcludesItFromListing()
    {
        var category = await SeedAsync(c => Category.Create("Endpoint Mugs " + Guid.CreateVersion7()));
        var productId = await SeedProductAsync("Mug", 9.99m, category.Id);

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("admin1", "admin"));
        var hideResponse = await client.PostAsync($"/api/v1/products/{productId}/hide", content: null);

        hideResponse.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var listResponse = await client.GetAsync($"/api/v1/products?categoryId={category.Id}");
        var page = await listResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        page.GetProperty("total").GetInt32().ShouldBe(0);

        var getResponse = await client.GetAsync($"/api/v1/products/{productId}");
        getResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var product = await getResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        product.GetProperty("isVisible").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task ShowProduct_WithAdminToken_MakesAHiddenProductVisibleAgain()
    {
        var category = await SeedAsync(c => Category.Create("Endpoint Mugs " + Guid.CreateVersion7()));
        var productId = await SeedProductAsync("Mug", 9.99m, category.Id);

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("admin1", "admin"));
        await client.PostAsync($"/api/v1/products/{productId}/hide", content: null);

        var showResponse = await client.PostAsync($"/api/v1/products/{productId}/show", content: null);

        showResponse.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var listResponse = await client.GetAsync($"/api/v1/products?categoryId={category.Id}");
        var page = await listResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        page.GetProperty("total").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task GetProductById_WithHiddenProductAndNoToken_ReturnsNotFound()
    {
        var category = await SeedAsync(c => Category.Create("Endpoint Mugs " + Guid.CreateVersion7()));
        var productId = await SeedProductAsync("Mug", 9.99m, category.Id);
        using var adminClient = factory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("admin1", "admin"));
        await adminClient.PostAsync($"/api/v1/products/{productId}/hide", content: null);

        using var anonymousClient = factory.CreateClient();
        var response = await anonymousClient.GetAsync($"/api/v1/products/{productId}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetProductById_WithHiddenProductAndCustomerToken_ReturnsNotFound()
    {
        var category = await SeedAsync(c => Category.Create("Endpoint Mugs " + Guid.CreateVersion7()));
        var productId = await SeedProductAsync("Mug", 9.99m, category.Id);
        using var adminClient = factory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("admin1", "admin"));
        await adminClient.PostAsync($"/api/v1/products/{productId}/hide", content: null);

        using var customerClient = factory.CreateClient();
        customerClient.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("customer1", "customer"));
        var response = await customerClient.GetAsync($"/api/v1/products/{productId}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetProductById_WithHiddenProductAndAdminToken_ReturnsIt()
    {
        var category = await SeedAsync(c => Category.Create("Endpoint Mugs " + Guid.CreateVersion7()));
        var productId = await SeedProductAsync("Mug", 9.99m, category.Id);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("admin1", "admin"));
        await client.PostAsync($"/api/v1/products/{productId}/hide", content: null);

        var response = await client.GetAsync($"/api/v1/products/{productId}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var product = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        product.GetProperty("isVisible").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task HideProduct_WithUnknownId_ReturnsNotFoundProblemWithCode()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("admin1", "admin"));

        var response = await client.PostAsync($"/api/v1/products/{Guid.CreateVersion7()}/hide", content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        problem.GetProperty("code").GetString().ShouldBe("catalog.product.not_found");
    }

    [Fact]
    public async Task GetCategories_ReturnsCreatedCategory()
    {
        var category = await SeedAsync(c => Category.Create("Endpoint Books " + Guid.CreateVersion7()));

        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/v1/categories");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var categories = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        categories.EnumerateArray().Any(c => c.GetProperty("id").GetGuid() == category.Id).ShouldBeTrue();
    }

    private async Task<Category> SeedAsync(Func<CatalogDbContext, Category> createCategory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var category = createCategory(db);
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        return category;
    }

    private async Task<Guid> SeedProductAsync(string name, decimal price, Guid categoryId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var product = Product.Create(name, "d", Money.Create(price, "EUR"), "https://example.test/p.png", categoryId);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product.Id;
    }
}
