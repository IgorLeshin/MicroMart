using Inventory.Domain;

namespace Inventory.Application;

// Port (ADR-0017 dependency-inversion): implemented by Inventory.Infrastructure.
public interface IStockRepository
{
    // Null when no admin has ever set a level for productId - inventory.openapi.yaml
    // is explicit that there is no implicit zero.
    Task<Stock?> GetByProductIdAsync(Guid productId, CancellationToken cancellationToken);

    // Upsert (PUT /stock/{productId}): the repository decides whether this is
    // the first call for productId (Stock.Create) or an update to an existing
    // record (Stock.Set) - the caller doesn't need to know which.
    Task<Stock> SetAsync(Guid productId, int quantity, DateTimeOffset now, CancellationToken cancellationToken);

    // FR-INV-04/NFR-ARC-04: one atomic operation (dedupe check + every item's
    // decrement + marking eventId processed, single SaveChanges - same shape
    // as Order.Infrastructure.OrderRepository.AddAsync's order+outbox write)
    // so a crash never leaves "decremented but not marked processed", which
    // would double-decrement on redelivery.
    Task<ApplyOrderCreatedResult> ApplyOrderCreatedAsync(
        Guid eventId, IReadOnlyList<OrderCreatedItem> items, DateTimeOffset now, CancellationToken cancellationToken);
}
