namespace BuildingBlocks.Messaging;

// Thin seam over Confluent.Kafka (ADR-0016) so OutboxRelayService doesn't
// depend on the client library directly - swapping the broker/client later
// touches only KafkaEventPublisher, not the relay's polling logic. Public:
// relay tests substitute it.
public interface IEventPublisher
{
    Task PublishAsync(string topic, string key, string payload, CancellationToken cancellationToken);
}
