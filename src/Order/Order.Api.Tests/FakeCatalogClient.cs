using Order.Application;

namespace Order.Api.Tests;

// Test double for ICatalogClient - no real Catalog/Keycloak service-account
// flow in these tests, same reasoning as Basket.Api.Tests' FakeCatalogClient.
public sealed class FakeCatalogClient : ICatalogClient
{
    private readonly Dictionary<Guid, CatalogProductSummary> _products = [];

    public void Seed(CatalogProductSummary product) => _products[product.Id] = product;

    public Task<IReadOnlyList<CatalogProductSummary>> GetProductsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CatalogProductSummary>>(
            productIds.Where(_products.ContainsKey).Select(id => _products[id]).ToList());
}
