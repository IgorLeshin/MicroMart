using System.Net.Http.Headers;
using System.Net.Http.Json;
using Order.Application;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Order.Infrastructure;

// ADR-0014: propagates the caller's own JWT (passed in per-call, not a fixed
// service identity like HttpCatalogClient) - this is an on-behalf-of-the-user
// call, so each request carries whichever user is actually checking out.
// Public, not internal, so Order.Infrastructure.Tests can exercise its
// transport-failure handling directly (same reasoning as HttpCatalogClient).
public sealed class HttpBasketClient(HttpClient httpClient) : IBasketClient
{
    public async Task<IReadOnlyList<BasketLine>> GetBasketItemsAsync(string bearerToken, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/basket");
            request.Headers.Authorization = AuthenticationHeaderValue.Parse(bearerToken);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            var basket = await response.Content.ReadFromJsonAsync<BasketResponse>(cancellationToken: cancellationToken)
                ?? throw new InvalidOperationException("Basket response body was empty.");
            return basket.Items.Select(i => new BasketLine(i.ProductId, i.Quantity)).ToList();
        }
        catch (Exception ex) when (ex is BrokenCircuitException or TimeoutRejectedException or HttpRequestException)
        {
            // docs/04 Polly section: a fake order can't be assembled from a
            // basket Order couldn't actually read - CreateOrderHandler maps
            // this to a 503, not to "basket empty" (which would look like a
            // valid, if uninteresting, business outcome).
            throw new DependencyUnavailableException("basket", ex);
        }
    }

    public async Task ClearBasketAsync(string bearerToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/api/v1/basket");
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(bearerToken);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private sealed record BasketResponse(IReadOnlyList<BasketItemResponse> Items);

    private sealed record BasketItemResponse(Guid ProductId, int Quantity);
}
