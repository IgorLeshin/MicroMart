using Order.Domain;

namespace Order.Application;

public interface IOrderRepository
{
    // Persists the order and its outbox row in one transaction (NFR-ARC-03) -
    // this port only promises atomicity between "the order exists" and "the
    // event to publish it is durably queued"; it does not know or construct
    // event envelopes itself, that is the caller's job (a future
    // create-order handler).
    Task AddAsync(CustomerOrder order, PendingEvent pendingEvent, DateTimeOffset now, CancellationToken cancellationToken);

    // Null, not throw, when the id doesn't exist - used both for the idempotent
    // replay path (FR-ORD-04) and by getOrderById (GetOrderByIdHandler adds
    // the ownership check on top).
    Task<CustomerOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    // FR-ORD-03: newest first (docs/api/order.openapi.yaml).
    Task<OrderPage> ListByUserIdAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken);
}
