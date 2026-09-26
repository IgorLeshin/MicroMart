namespace Order.Infrastructure;

// Transactional outbox row (NFR-ARC-03): written in the same SaveChangesAsync
// call as the CustomerOrder it describes, so "the order was created" and "the
// event to tell Inventory about it" either both commit or neither does. A
// separate relay (not built yet - the next phase-3 step) will poll
// ProcessedAt IS NULL rows, publish them to Kafka, and stamp ProcessedAt.
// Internal: nothing outside Order.Infrastructure needs to know this table
// exists - IOrderRepository (Order.Application) only exposes primitives.
internal sealed class OutboxMessage
{
    public Guid Id { get; init; }
    public string Type { get; init; } = null!;
    public string Key { get; init; } = null!;
    public string Payload { get; init; } = null!;
    public DateTimeOffset OccurredAt { get; init; }
    public DateTimeOffset? ProcessedAt { get; set; }
}
