using Confluent.Kafka;

namespace Order.Infrastructure;

internal sealed class KafkaEventPublisher(IProducer<string, string> producer) : IEventPublisher
{
    public async Task PublishAsync(string topic, string key, string payload, CancellationToken cancellationToken) =>
        await producer.ProduceAsync(topic, new Message<string, string> { Key = key, Value = payload }, cancellationToken);
}
