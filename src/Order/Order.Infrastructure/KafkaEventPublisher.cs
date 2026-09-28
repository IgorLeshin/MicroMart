using System.Diagnostics;
using System.Text;
using BuildingBlocks.Observability;
using Confluent.Kafka;

namespace Order.Infrastructure;

// Public, not internal: KafkaEventPublisherTests constructs it directly
// without InternalsVisibleTo - same precedent as
// Inventory.Infrastructure.KafkaDeadLetterPublisher (PR-0061).
public sealed class KafkaEventPublisher(IProducer<string, string> producer) : IEventPublisher
{
    // docs/04 "OpenTelemetry": Confluent.Kafka has no OTel instrumentation of
    // its own, so this manually creates the "<topic> publish" span
    // (NFR-OBS-02) - registered with the SDK via AddMicroMartObservability's
    // configureTracing callback in Order.Api/Program.cs (tracing.AddSource).
    private static readonly ActivitySource ActivitySource = new("Order.Infrastructure.Kafka");

    public async Task PublishAsync(string topic, string key, string payload, CancellationToken cancellationToken)
    {
        using var activity = ActivitySource.StartActivity($"{topic} publish", ActivityKind.Producer);
        activity?.SetTag("messaging.system", "kafka");
        activity?.SetTag("messaging.destination.name", topic);

        var message = new Message<string, string> { Key = key, Value = payload, Headers = [] };
        KafkaTraceContext.Inject(activity, (name, value) => message.Headers.Add(name, Encoding.UTF8.GetBytes(value)));

        await producer.ProduceAsync(topic, message, cancellationToken);
    }
}
