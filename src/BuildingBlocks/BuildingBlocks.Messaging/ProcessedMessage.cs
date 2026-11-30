namespace BuildingBlocks.Messaging;

// NFR-ARC-04 / docs/06 "Delivery and consumers": dedupe row keyed by eventId
// - its existence means the event with that id has already been applied, so
// a redelivery is a no-op. An IMessageHandler inserts it in the same
// transaction as the effect it guards. Shared since phase 6 (was
// Inventory.Infrastructure.ProcessedMessage); each consuming service has its
// own processed_messages table in its own database.
public sealed class ProcessedMessage
{
    public Guid EventId { get; init; }
    public DateTimeOffset ProcessedAt { get; init; }
}
