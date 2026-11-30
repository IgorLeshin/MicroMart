namespace BuildingBlocks.Messaging;

// What a handler gets for one consumed event: the routing fields already
// read from the envelope, plus the raw JSON for the handler to parse
// against its own event schema (docs/api/events/schemas) - DTOs of events
// are not shared between services (docs/04 "Repository (monorepo)").
public sealed record ConsumedEvent(Guid EventId, string EventType, string Topic, string Key, string Payload);

// One implementation per event type a service consumes, registered keyed by
// eventType (AddMessageHandler). KafkaConsumerService resolves it in a fresh
// DI scope per message, so a handler can take a scoped DbContext. A handler
// must be idempotent on EventId (NFR-ARC-04) - delivery is at-least-once.
// Throwing means a processing failure: retry with backoff, then DLQ
// (KafkaRetryPolicy).
public interface IMessageHandler
{
    Task HandleAsync(ConsumedEvent message, CancellationToken cancellationToken);
}
