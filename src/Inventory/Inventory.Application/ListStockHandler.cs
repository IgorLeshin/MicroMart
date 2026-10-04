using Inventory.Domain;

namespace Inventory.Application;

// listStock (inventory.openapi.yaml): one request for a page of the admin
// product list instead of one getStock per row (phase 6.1).
public sealed class ListStockHandler(IStockRepository repository)
{
    // The pageSize cap of docs/06 - one page of products is the use case.
    public const int MaxProductIds = 100;

    // Repeated ids count once; the endpoint has already checked the count.
    public Task<IReadOnlyList<Stock>> HandleAsync(
        IEnumerable<Guid> productIds, CancellationToken cancellationToken = default) =>
        repository.GetByProductIdsAsync(productIds.ToHashSet(), cancellationToken);
}
