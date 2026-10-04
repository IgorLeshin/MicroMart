using Inventory.Domain;

namespace Inventory.Application;

// Port (ADR-0017 dependency-inversion): implemented by Inventory.Infrastructure.
public interface IStockRepository
{
    // Null when no admin has ever set a level for productId - inventory.openapi.yaml
    // is explicit that there is no implicit zero.
    Task<Stock?> GetByProductIdAsync(Guid productId, CancellationToken cancellationToken);

    // listStock: only products that have a level; the rest are simply absent.
    Task<IReadOnlyList<Stock>> GetByProductIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken);

    // Upsert (PUT /stock/{productId}): the repository decides whether this is
    // the first call for productId (Stock.Create) or an update to an existing
    // record (Stock.Set) - the caller doesn't need to know which.
    Task<Stock> SetAsync(Guid productId, int quantity, DateTimeOffset now, CancellationToken cancellationToken);
}
