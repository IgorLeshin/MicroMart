using System.Globalization;
using System.Net.Http.Json;
using Order.Application;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Order.Infrastructure;

// Public, not internal, so Order.Infrastructure.Tests can exercise its
// transport-failure handling directly (same reasoning as
// Basket.Infrastructure's own HttpCatalogClient).
public sealed class HttpCatalogClient(HttpClient httpClient) : ICatalogClient
{
    public async Task<IReadOnlyList<CatalogProductSummary>> GetProductsAsync(
        IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken)
    {
        if (productIds.Count == 0)
        {
            return [];
        }

        IReadOnlyList<ProductSummaryResponse> summaries;
        try
        {
            using var response = await httpClient.PostAsJsonAsync("/api/v1/products/batch", new { productIds }, cancellationToken);
            response.EnsureSuccessStatusCode();
            summaries = await response.Content.ReadFromJsonAsync<IReadOnlyList<ProductSummaryResponse>>(cancellationToken: cancellationToken)
                ?? [];
        }
        catch (Exception ex) when (ex is BrokenCircuitException or TimeoutRejectedException or HttpRequestException)
        {
            // docs/04 Polly section: unlike Basket's read-path (a partial
            // Catalog outage can be degraded to "unavailable"), Order is
            // about to place a paid order - a dependency outage here must
            // fail the checkout outright (503), not silently proceed on
            // incomplete data. CreateOrderHandler maps this to
            // CreateOrderFailureReason.DependencyUnavailable.
            throw new DependencyUnavailableException("catalog", ex);
        }

        return summaries
            .Select(s => new CatalogProductSummary(
                s.Id, s.Name, decimal.Parse(s.Price.Amount, NumberStyles.Number, CultureInfo.InvariantCulture), s.Price.Currency, s.IsVisible))
            .ToList();
    }

    private sealed record ProductSummaryResponse(Guid Id, string Name, MoneyResponse Price, bool IsVisible);

    private sealed record MoneyResponse(string Amount, string Currency);
}
