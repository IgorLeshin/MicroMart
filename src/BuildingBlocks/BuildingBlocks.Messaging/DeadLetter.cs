using System.Globalization;
using System.Text;
using Confluent.Kafka;

namespace BuildingBlocks.Messaging;

// Headers KafkaConsumerService attaches when it gives up on a message
// (docs/06: "<topic>.dlq"). Only the exception's type name is recorded, not
// its Message - the failure could wrap DB values (NFR-SEC-06); the
// structured log line next to it has the full exception.
public static class DeadLetterHeaders
{
    public const string OriginalTopicKey = "x-original-topic";
    public const string AttemptsKey = "x-attempts";
    public const string FailureReasonKey = "x-failure-reason";

    public static IReadOnlyDictionary<string, string> Build(string originalTopic, int attempts, Exception error) =>
        new Dictionary<string, string>
        {
            [OriginalTopicKey] = originalTopic,
            [AttemptsKey] = attempts.ToString(CultureInfo.InvariantCulture),
            [FailureReasonKey] = error.GetType().Name,
        };
}

// Seam over Confluent.Kafka so KafkaConsumerService can be tested with a fake.
public interface IDeadLetterPublisher
{
    Task PublishAsync(
        string topic, string key, string payload, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken);
}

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
