namespace Payment.Application;

// An event to publish through the transactional outbox (NFR-ARC-03), same
// shape as Order/Inventory's PendingEvent (per-service copy: Application
// layers do not reference BuildingBlocks.Messaging). Key is the Kafka
// partition key - the orderId for every saga event (docs/07).
public sealed record PendingEvent(Guid Id, string Type, string Key, string Payload);
