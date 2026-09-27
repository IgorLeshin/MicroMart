namespace Inventory.Infrastructure;

// NFR-ARC-04/06-api-and-event-conventions.md: dedupe table keyed by eventId -
// its mere existence for a given eventId means the order.created it came
// from has already decremented stock; a redelivery is a no-op. Internal,
// same reasoning as Order.Infrastructure.IdempotencyRecord - Inventory.Application
// only sees ApplyOrderCreatedResult.WasDuplicate, not this row shape.
internal sealed class ProcessedMessage
{
    public Guid EventId { get; init; }
    public DateTimeOffset ProcessedAt { get; init; }
}
