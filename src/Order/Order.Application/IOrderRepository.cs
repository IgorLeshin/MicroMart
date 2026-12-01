using Order.Domain;

namespace Order.Application;

public interface IOrderRepository
{
    // Persists the order, its saga, the saga's first commands (NFR-ARC-03)
    // and the idempotency key (FR-ORD-04) in one transaction - this port only
    // promises atomicity; it does not know or construct envelopes itself,
    // that is the caller's job (CreateOrderHandler, OrderCommands). False,
    // with nothing persisted, when this user's key already belongs to an
    // order: a concurrent request with the same key committed first.
    Task<bool> AddAsync(
        CustomerOrder order, OrderSaga saga, IReadOnlyList<PendingEvent> messages, Guid idempotencyKey,
        DateTimeOffset now, CancellationToken cancellationToken);

    // Null, not throw, when the id doesn't exist - used both for the idempotent
    // replay path (FR-ORD-04) and by getOrderById (GetOrderByIdHandler adds
    // the ownership check on top). Read-only (not tracked).
    Task<CustomerOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    // FR-ORD-03/08: newest first (docs/api/order.openapi.yaml). userId null
    // means every user's orders - who may ask for that is the caller's check
    // (ListOrdersHandler), not this port's.
    Task<OrderPage> ListAsync(Guid? userId, OrderStatus? status, int page, int pageSize, CancellationToken cancellationToken);

    // Saga transitions (docs/07). Always a fresh read: anything loaded
    // earlier in this unit of work is discarded, so a retry after
    // OrderConcurrencyException sees what the winner wrote. Changes made to
    // the returned order are saved by SaveTransitionAsync.
    Task<CustomerOrder?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    // The saga of the order, tracked like the order - call after
    // GetForUpdateAsync (which resets the unit of work). Null for orders
    // that were already final before orchestration (docs/07 "Transition from choreography").
    Task<OrderSaga?> GetSagaForUpdateAsync(Guid orderId, CancellationToken cancellationToken);

    // getOrderSaga (admin). Read-only.
    Task<OrderSaga?> GetSagaAsync(Guid orderId, CancellationToken cancellationToken);

    Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken);

    // One transaction: the order and saga loaded for update (each checked
    // against its concurrency token), messages into the outbox,
    // processedEventId into processed_messages when not null. Throws
    // OrderConcurrencyException if either row changed since it was read.
    Task SaveTransitionAsync(
        IReadOnlyList<PendingEvent> messages, Guid? processedEventId, DateTimeOffset now, CancellationToken cancellationToken);

    // FR-ORD-07: ids of orders whose saga is still Reserving/Charging and
    // started before the cutoff, oldest first.
    Task<IReadOnlyList<Guid>> ListOverdueAsync(DateTimeOffset createdBefore, int limit, CancellationToken cancellationToken);

    // docs/07 timeouts: sagas still Compensating since before the cutoff.
    Task<IReadOnlyList<OrderSaga>> ListStuckCompensationsAsync(DateTimeOffset updatedBefore, int limit, CancellationToken cancellationToken);
}
