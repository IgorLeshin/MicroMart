namespace Order.Application;

// ADR-0014: Order calls Catalog's batchGetProducts with its own Client
// Credentials identity, not the caller's JWT - pricing/naming isn't
// user-specific, even though it happens during one specific user's checkout
// (ADR-0013). A separate client from Basket's own ICatalogClient of the same
// name/shape (Basket.Infrastructure) - services never share code, only the
// wire contract (docs/api/catalog.openapi.yaml).
public interface ICatalogClient
{
    Task<IReadOnlyList<CatalogProductSummary>> GetProductsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken);
}

public sealed record CatalogProductSummary(Guid Id, string Name, decimal Amount, string Currency, bool IsVisible);
