namespace BuildingBlocks.Messaging;

// Transactional outbox row (NFR-ARC-03): a service adds it in the same
// SaveChangesAsync call as the state change it describes, so "the change
// happened" and "the event about it" either both commit or neither does;
// OutboxRelayService<TContext> later publishes it and stamps ProcessedAt.
// Shared since phase 6 (was Order.Infrastructure.OutboxMessage) because
// Inventory and Payment publish too - but only the code is shared: each
// service has its own outbox_messages table in its own database
// (NFR-ARC-01). Public because each service's repository writes it directly.
public sealed class OutboxMessage
{
    public Guid Id { get; init; }
    public string Type { get; init; } = null!;
    public string Key { get; init; } = null!;
    public string Payload { get; init; } = null!;
    public DateTimeOffset OccurredAt { get; init; }
    public DateTimeOffset? ProcessedAt { get; set; }
}
