using Basket.Infrastructure;

namespace Basket.Api.Tests;

// Test double for ICatalogClient - these Api tests exercise Basket in
// isolation (no real Catalog/Keycloak service-account flow), same reasoning
// as BasketApiFactory swapping Redis for an in-memory cache. Tests seed
// entries directly; an id with nothing seeded comes back "not found", same
// as how the real batchGetProducts silently omits unknown ids (ADR-0013).
public sealed class FakeCatalogClient : ICatalogClient
{
    private readonly Dictionary<Guid, CatalogProductSummary> _products = [];

    public void Seed(CatalogProductSummary product) => _products[product.Id] = product;

    public Task<IReadOnlyList<CatalogProductSummary>> GetProductsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CatalogProductSummary>>(
            productIds.Where(_products.ContainsKey).Select(id => _products[id]).ToList());
}
