namespace Order.Application;

// What IOrderRepository needs to durably queue via the transactional outbox
// (NFR-ARC-03) - id/type/key/payload the caller (a future create-order
// handler) builds from the event envelope conventions
// (06-api-and-event-conventions.md); the repository only persists it, it
// does not know what an event envelope looks like. Key is the Kafka
// partition key (docs/06: the aggregate id, e.g. orderId) - stored alongside
// the payload so the relay (Order.Infrastructure) never has to parse JSON to
// find it.
public sealed record PendingEvent(Guid Id, string Type, string Key, string Payload);
