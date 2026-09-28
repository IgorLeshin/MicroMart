using System.Text;
using Confluent.Kafka;

namespace Inventory.Infrastructure;

// Public, not internal: KafkaDeadLetterPublisherTests constructs it directly
// without InternalsVisibleTo - this codebase already settled that question
// the same way for Order.Infrastructure.HttpCatalogClient/HttpBasketClient
// (PR-0060).
public sealed class KafkaDeadLetterPublisher(IProducer<string, string> producer) : IDeadLetterPublisher
{
    public async Task PublishAsync(
        string topic, string key, string payload, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken)
    {
        var message = new Message<string, string> { Key = key, Value = payload, Headers = [] };
        foreach (var (headerKey, headerValue) in headers)
        {
            message.Headers.Add(headerKey, Encoding.UTF8.GetBytes(headerValue));
        }

        await producer.ProduceAsync(topic, message, cancellationToken);
    }
}
