namespace Inventory.Infrastructure;

// Thin seam over Confluent.Kafka (ADR-0016), same reasoning as
// Order.Infrastructure.IEventPublisher - OrderCreatedConsumerService doesn't
// depend on the client library directly, and can be tested with a fake.
// Public (not internal): OrderCreatedConsumerService's own tests will
// substitute it directly, same as OutboxRelayServiceTests does with
// IEventPublisher.
public interface IDeadLetterPublisher
{
    Task PublishAsync(
        string topic, string key, string payload, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken);
}
