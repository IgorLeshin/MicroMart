using System.Net.Http.Headers;
using System.Net.Http.Json;
using Order.Application;

namespace Order.Infrastructure;

// ADR-0014: propagates the caller's own JWT (passed in per-call, not a fixed
// service identity like HttpCatalogClient) - this is an on-behalf-of-the-user
// call, so each request carries whichever user is actually checking out.
internal sealed class HttpBasketClient(HttpClient httpClient) : IBasketClient
{
    public async Task<IReadOnlyList<BasketLine>> GetBasketItemsAsync(string bearerToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/basket");
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(bearerToken);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var basket = await response.Content.ReadFromJsonAsync<BasketResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Basket response body was empty.");
        return basket.Items.Select(i => new BasketLine(i.ProductId, i.Quantity)).ToList();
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
