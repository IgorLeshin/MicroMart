namespace Order.Application;

// FR-ORD-04: a repeat POST /orders with the same Idempotency-Key returns the
// same order instead of creating a second one. A key belongs to the user who
// sent it (FR-IDN-03). Lookup only: the key is written by
// IOrderRepository.AddAsync, in the order's own transaction.
public interface IIdempotencyStore
{
    Task<Guid?> FindOrderIdAsync(Guid userId, Guid idempotencyKey, CancellationToken cancellationToken);
}
