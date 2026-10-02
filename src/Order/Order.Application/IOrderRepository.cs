using Order.Domain;

namespace Order.Application;

public interface IOrderRepository
{
    // Persists the order and its outbox row in one transaction (NFR-ARC-03) -
    // this port only promises atomicity between "the order exists" and "the
    // event to publish it is durably queued"; it does not know or construct
    // event envelopes itself, that is the caller's job (CreateOrderHandler).
    Task AddAsync(CustomerOrder order, PendingEvent pendingEvent, DateTimeOffset now, CancellationToken cancellationToken);

    // Null, not throw, when the id doesn't exist - used both for the idempotent
    // replay path (FR-ORD-04) and by getOrderById (GetOrderByIdHandler adds
    // the ownership check on top). Read-only (not tracked).
    Task<CustomerOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    // FR-ORD-03: newest first (docs/api/order.openapi.yaml).
    Task<OrderPage> ListByUserIdAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken);

    // Saga transitions (docs/07). Always a fresh read: anything loaded
    // earlier in this unit of work is discarded, so a retry after
    // OrderConcurrencyException sees what the winner wrote. Changes made to
    // the returned order are saved by SaveTransitionAsync.
    Task<CustomerOrder?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken);

    // One transaction: the order loaded by GetForUpdateAsync (checked against
    // its concurrency token), pendingEvent into the outbox, processedEventId
    // into processed_messages - each only when not null. Throws
    // OrderConcurrencyException if the order changed since it was read.
    Task SaveTransitionAsync(PendingEvent? pendingEvent, Guid? processedEventId, DateTimeOffset now, CancellationToken cancellationToken);

    // FR-ORD-07: ids of Created/Confirmed orders created before the cutoff,
    // oldest first.
    Task<IReadOnlyList<Guid>> ListOverdueAsync(DateTimeOffset createdBefore, int limit, CancellationToken cancellationToken);
}
