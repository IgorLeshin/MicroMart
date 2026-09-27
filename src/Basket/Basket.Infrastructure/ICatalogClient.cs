namespace Basket.Infrastructure;

// Port over Catalog's batchGetProducts (FR-CAT-06) - every basket response is
// enriched with a live name/price/availability lookup (FR-BSK-03/05) rather
// than a stored copy (ADR-0013). Public: BasketEndpoints (Api) calls this
// directly to build the response, and Basket.Api.Tests substitutes it - no
// real Catalog/Keycloak service-account flow in those tests.
public interface ICatalogClient
{
    Task<IReadOnlyList<CatalogProductSummary>> GetProductsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken);
}

public sealed record CatalogProductSummary(Guid Id, string Name, decimal Amount, string Currency, bool IsVisible);
