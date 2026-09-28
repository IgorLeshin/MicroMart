using System.Net;
using System.Net.Http.Json;
using Order.Application;

namespace Order.Infrastructure.Tests;

public sealed class HttpCatalogClientTests
{
    [Fact]
    public async Task GetProductsAsync_ThrowsDependencyUnavailableException_WhenCatalogIsUnreachable()
    {
        // docs/04 Polly section: unlike Basket's read path, Order is about to
        // place a paid order - a Catalog outage must fail checkout outright,
        // not silently proceed on incomplete data.
        using var httpClient = new HttpClient(new FaultyHandler()) { BaseAddress = new Uri("http://catalog") };
        var client = new HttpCatalogClient(httpClient);

        var exception = await Should.ThrowAsync<DependencyUnavailableException>(
            () => client.GetProductsAsync([Guid.CreateVersion7()], CancellationToken.None));

        exception.DependencyName.ShouldBe("catalog");
    }

    [Fact]
    public async Task GetProductsAsync_ReturnsMappedSummaries_OnSuccess()
    {
        var productId = Guid.CreateVersion7();
        using var httpClient = new HttpClient(new StubHandler(productId)) { BaseAddress = new Uri("http://catalog") };
        var client = new HttpCatalogClient(httpClient);

        var result = await client.GetProductsAsync([productId], CancellationToken.None);

        result.ShouldHaveSingleItem();
        result[0].Id.ShouldBe(productId);
        result[0].Name.ShouldBe("Mug");
        result[0].Amount.ShouldBe(9.99m);
        result[0].Currency.ShouldBe("EUR");
        result[0].IsVisible.ShouldBeTrue();
    }

    private sealed class StubHandler(Guid productId) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new[]
                {
                    new { id = productId, name = "Mug", price = new { amount = "9.99", currency = "EUR" }, isVisible = true },
                }),
            };
            return Task.FromResult(response);
        }
    }
}
