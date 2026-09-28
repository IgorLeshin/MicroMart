using System.Globalization;

namespace Inventory.Infrastructure;

// Builds the Kafka message headers OrderCreatedConsumerService attaches when
// it gives up on a message (docs/06: "<топик>.dlq"). Pure/no I/O, so the
// header contents are unit-testable without a broker. Only the exception's
// type name is recorded, not its Message - the underlying failure could
// wrap DB values (NFR-SEC-06), and the type name is enough to triage from
// Aspire Dashboard alongside the structured log line that has the full
// exception.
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
