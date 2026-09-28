using System.Net;
using System.Net.Http.Json;
using Order.Application;

namespace Order.Infrastructure.Tests;

public sealed class HttpBasketClientTests
{
    [Fact]
    public async Task GetBasketItemsAsync_ThrowsDependencyUnavailableException_WhenBasketIsUnreachable()
    {
        using var httpClient = new HttpClient(new FaultyHandler()) { BaseAddress = new Uri("http://basket") };
        var client = new HttpBasketClient(httpClient);

        var exception = await Should.ThrowAsync<DependencyUnavailableException>(
            () => client.GetBasketItemsAsync("Bearer test-token", CancellationToken.None));

        exception.DependencyName.ShouldBe("basket");
    }

    [Fact]
    public async Task GetBasketItemsAsync_ReturnsMappedLines_OnSuccess()
    {
        var productId = Guid.CreateVersion7();
        using var httpClient = new HttpClient(new StubHandler(productId)) { BaseAddress = new Uri("http://basket") };
        var client = new HttpBasketClient(httpClient);

        var result = await client.GetBasketItemsAsync("Bearer test-token", CancellationToken.None);

        result.ShouldHaveSingleItem();
        result[0].ProductId.ShouldBe(productId);
        result[0].Quantity.ShouldBe(2);
    }

    [Fact]
    public async Task ClearBasketAsync_PropagatesTheRawTransportException_WhenBasketIsUnreachable()
    {
        // ADR-0013/CreateOrderHandler's own comment: a failed post-order
        // basket clear is a known, accepted gap, not routed through
        // DependencyUnavailableException like the read path above - this
        // pins that as an explicit, intentional difference, not an oversight.
        using var httpClient = new HttpClient(new FaultyHandler()) { BaseAddress = new Uri("http://basket") };
        var client = new HttpBasketClient(httpClient);

        await Should.ThrowAsync<HttpRequestException>(() => client.ClearBasketAsync("Bearer test-token", CancellationToken.None));
    }

    private sealed class StubHandler(Guid productId) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    items = new[] { new { productId, quantity = 2 } },
                }),
            };
            return Task.FromResult(response);
        }
    }
}
