using Order.Application;

namespace Order.Api.Tests;

// Test double for ICatalogClient - no real Catalog/Keycloak service-account
// flow in these tests, same reasoning as Basket.Api.Tests' FakeCatalogClient.
public sealed class FakeCatalogClient : ICatalogClient
{
    private readonly Dictionary<Guid, CatalogProductSummary> _products = [];
    private readonly HashSet<Guid> _unavailableProductIds = [];

    public void Seed(CatalogProductSummary product) => _products[product.Id] = product;

    // Simulates Catalog being fully down for a checkout whose basket
    // contains this product id (docs/04 Polly section) - CreateOrderHandler
    // must see a DependencyUnavailableException, not a normal response.
    public void SeedUnavailable(Guid productId) => _unavailableProductIds.Add(productId);

    public Task<IReadOnlyList<CatalogProductSummary>> GetProductsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken)
    {
        if (productIds.Any(_unavailableProductIds.Contains))
        {
            throw new DependencyUnavailableException("catalog", new HttpRequestException("Simulated Catalog outage."));
        }

        return Task.FromResult<IReadOnlyList<CatalogProductSummary>>(
            productIds.Where(_products.ContainsKey).Select(id => _products[id]).ToList());
    }
}
