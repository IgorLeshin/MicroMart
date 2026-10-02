using System.Diagnostics;
using System.Text;
using BuildingBlocks.Observability;
using Confluent.Kafka;

namespace BuildingBlocks.Messaging;

public sealed class KafkaEventPublisher(IProducer<string, string> producer) : IEventPublisher
{
    public async Task PublishAsync(string topic, string key, string payload, CancellationToken cancellationToken)
    {
        using var activity = MessagingTelemetry.ActivitySource.StartActivity($"{topic} publish", ActivityKind.Producer);
        activity?.SetTag("messaging.system", "kafka");
        activity?.SetTag("messaging.destination.name", topic);

        var message = new Message<string, string> { Key = key, Value = payload, Headers = [] };
        KafkaTraceContext.Inject(activity, (name, value) => message.Headers.Add(name, Encoding.UTF8.GetBytes(value)));

        await producer.ProduceAsync(topic, message, cancellationToken);
    }
}
