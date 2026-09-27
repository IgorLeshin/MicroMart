using System.Globalization;
using System.Net.Http.Json;
using Order.Application;

namespace Order.Infrastructure;

internal sealed class HttpCatalogClient(HttpClient httpClient) : ICatalogClient
{
    public async Task<IReadOnlyList<CatalogProductSummary>> GetProductsAsync(
        IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken)
    {
        if (productIds.Count == 0)
        {
            return [];
        }

        using var response = await httpClient.PostAsJsonAsync("/api/v1/products/batch", new { productIds }, cancellationToken);
        response.EnsureSuccessStatusCode();
        var summaries = await response.Content.ReadFromJsonAsync<IReadOnlyList<ProductSummaryResponse>>(cancellationToken: cancellationToken)
            ?? [];

        return summaries
            .Select(s => new CatalogProductSummary(
                s.Id, s.Name, decimal.Parse(s.Price.Amount, NumberStyles.Number, CultureInfo.InvariantCulture), s.Price.Currency, s.IsVisible))
            .ToList();
    }

    private sealed record ProductSummaryResponse(Guid Id, string Name, MoneyResponse Price, bool IsVisible);

    private sealed record MoneyResponse(string Amount, string Currency);
}
