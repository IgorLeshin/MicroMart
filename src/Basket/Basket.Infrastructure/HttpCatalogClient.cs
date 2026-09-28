using System.Globalization;
using System.Net.Http.Json;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Basket.Infrastructure;

// Public, not internal, so Basket.Infrastructure.Tests can exercise its
// transport-failure handling directly (repo convention per
// BasketRetentionCleanupService's own note: widen visibility for tests
// instead of adding InternalsVisibleTo).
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
            // docs/04 Polly section: a full Catalog outage (retries exhausted
            // or the circuit is open) is indistinguishable from "Catalog
            // knows about none of these products" - BasketMappingExtensions
            // already treats an id missing from the response as unavailable
            // (PR-0046), so this reuses that path rather than throwing
            // (NFR-REL-02: Catalog going down doesn't break Basket).
            return [];
        }

        return summaries
            .Select(s => new CatalogProductSummary(
                s.Id, s.Name, decimal.Parse(s.Price.Amount, NumberStyles.Number, CultureInfo.InvariantCulture), s.Price.Currency, s.IsVisible))
            .ToList();
    }

    private sealed record ProductSummaryResponse(Guid Id, string Name, MoneyResponse Price, bool IsVisible);

    private sealed record MoneyResponse(string Amount, string Currency);
}
