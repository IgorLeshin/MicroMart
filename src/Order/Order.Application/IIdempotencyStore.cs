namespace Order.Application;

// FR-ORD-04: a repeat POST /orders with the same Idempotency-Key returns the
// same order instead of creating a second one, for 24h. This port only
// remembers "this key already produced this orderId" - CreateOrderHandler
// decides what happens with that (re-fetch and return the same order).
public interface IIdempotencyStore
{
    Task<Guid?> FindOrderIdAsync(Guid idempotencyKey, CancellationToken cancellationToken);

    Task RecordAsync(Guid idempotencyKey, Guid orderId, DateTimeOffset now, CancellationToken cancellationToken);
}
