namespace Order.Infrastructure;

// FR-ORD-04: maps a caller-chosen Idempotency-Key to the order it produced,
// per user (FR-IDN-03).
// Internal - IIdempotencyStore (Order.Application) only exposes Guid?, not
// this row shape. No expiry column/cleanup job yet (YAGNI - "24h" bounds
// what a replay honors, not storage growth; nothing here fails if a stale
// key is never purged, so a cleanup job is deferred until it is needed).
internal sealed class IdempotencyRecord
{
    public Guid UserId { get; init; }
    public Guid IdempotencyKey { get; init; }
    public Guid OrderId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
