using System.Diagnostics;
using System.Text;
using BuildingBlocks.Observability;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BuildingBlocks.Messaging;

public sealed record KafkaConsumerOptions(IReadOnlyList<string> Topics, KafkaRetryPolicy RetryPolicy);

// One consume loop per service (NFR-ARC-04), over every topic it subscribes
// to. Moved from Inventory.Infrastructure.OrderCreatedConsumerService in
// phase 6 with the same retry/seek/DLQ/commit behavior; what changed is
// that it dispatches by the envelope's eventType to an IMessageHandler
// registered for that type, and commits any type without a handler with no
// action (docs/06 "Диспетчеризация по eventType").
//
// Confluent.Kafka's IConsumer.Consume is blocking (no async API), so the
// loop runs on a dedicated thread via Task.Run. Auto-commit is disabled: the
// offset is committed only after the handler's DB transaction has committed,
// or after the message has been dead-lettered. A crash in between means
// redelivery, which the handler's eventId dedupe makes a no-op.
//
// docs/06 "Доставка и потребители": up to RetryPolicy.MaxAttempts attempts
// with backoff, then the payload is forwarded as-is to "<topic>.dlq" and the
// offset is committed so consumption moves on.
public sealed partial class KafkaConsumerService(
    IConsumer<string, string> consumer,
    IServiceScopeFactory scopeFactory,
    IDeadLetterPublisher deadLetterPublisher,
    KafkaConsumerOptions options,
    ILogger<KafkaConsumerService> logger) : BackgroundService
{
    // Attempt count per (topic, partition, offset) - in-memory only, reset on
    // process restart. Consume() advances the fetch position on every call
    // regardless of commit, so a failed message is retried only because
    // HandleProcessingFailure Seeks back to it. Normally empty.
    private readonly Dictionary<TopicPartitionOffset, int> attempts = new();

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.Run(() => RunLoop(stoppingToken), stoppingToken);

    private void RunLoop(CancellationToken stoppingToken)
    {
        consumer.Subscribe(options.Topics);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string> result;
                try
                {
                    result = consumer.Consume(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ConsumeException ex)
                {
                    LogConsumeFailed(ex);
                    continue;
                }

                try
                {
                    ProcessAsync(result, stoppingToken).GetAwaiter().GetResult();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    HandleProcessingFailure(result, ex, stoppingToken);
                    continue;
                }

                try
                {
                    consumer.Commit(result);
                    attempts.Remove(result.TopicPartitionOffset);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Processing already succeeded and its DB transaction is
                    // committed - only the offset commit failed. Redelivery is
                    // a safe no-op (eventId dedupe), so seek back to force it,
                    // but do NOT count this against the retry/DLQ budget: that
                    // could eventually dead-letter a message that was applied.
                    LogCommitFailed(ex, result.Topic, result.Message.Key);
                    TrySeek(result);
                }
            }
        }
        finally
        {
            consumer.Close();
        }
    }

    private void HandleProcessingFailure(ConsumeResult<string, string> result, Exception error, CancellationToken stoppingToken)
    {
        var policy = options.RetryPolicy;
        var attempt = attempts.GetValueOrDefault(result.TopicPartitionOffset) + 1;
        attempts[result.TopicPartitionOffset] = attempt;

        if (attempt < policy.MaxAttempts)
        {
            LogProcessingFailed(error, result.Topic, result.Message.Key, attempt, policy.MaxAttempts);
            TrySeek(result);
            Wait(policy.BackoffDelay(attempt), stoppingToken);
            return;
        }

        try
        {
            var headers = DeadLetterHeaders.Build(result.Topic, attempt, error);
            deadLetterPublisher.PublishAsync($"{result.Topic}.dlq", result.Message.Key, result.Message.Value, headers, stoppingToken)
                .GetAwaiter().GetResult();
            MessagingTelemetry.DeadLettered.Add(1, new KeyValuePair<string, object?>("topic", result.Topic));
            LogDeadLettered(error, result.Topic, result.Message.Key, attempt);

            consumer.Commit(result);
            attempts.Remove(result.TopicPartitionOffset);
        }
        catch (Exception dlqError) when (dlqError is not OperationCanceledException)
        {
            // The DLQ publish (or the commit after it) failed - seek back and
            // do not commit, so the message is redelivered and this branch
            // retried. attempt already sits at MaxAttempts, so the next
            // redelivery comes straight back here.
            TrySeek(result);
            LogDeadLetterPublishFailed(dlqError, result.Topic, result.Message.Key);
            Wait(policy.DeadLetterPublishRetryDelay, stoppingToken);
        }
    }

    // Seek() itself can throw (e.g. the partition was revoked by a rebalance
    // mid-retry). Every call site is already reacting to a failure, so a
    // second failure must not crash RunLoop and stop consumption of every
    // other message - logged as Critical instead.
    private void TrySeek(ConsumeResult<string, string> result)
    {
        try
        {
            consumer.Seek(result.TopicPartitionOffset);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogSeekFailed(ex, result.Topic, result.Message.Key);
        }
    }

    private static void Wait(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            Task.Delay(delay, cancellationToken).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            // Shutdown during backoff - the loop condition ends it next.
        }
    }

    private async Task ProcessAsync(ConsumeResult<string, string> result, CancellationToken cancellationToken)
    {
        var headers = result.Message.Headers;
        var parentContext = KafkaTraceContext.ExtractParentContext(name =>
            headers is not null && headers.TryGetLastBytes(name, out var bytes) ? Encoding.UTF8.GetString(bytes) : null);
        using var activity = MessagingTelemetry.ActivitySource.StartActivity(
            $"{result.Topic} process", ActivityKind.Consumer, parentContext ?? default);
        activity?.SetTag("messaging.system", "kafka");
        activity?.SetTag("messaging.destination.name", result.Topic);

        var payload = result.Message.Value;
        var eventType = EventEnvelope.ReadEventType(payload);
        activity?.SetTag("micromart.event.type", eventType);

        using var scope = scopeFactory.CreateScope();
        var handler = scope.ServiceProvider.GetKeyedService<IMessageHandler>(eventType);
        if (handler is null)
        {
            LogUnhandledTypeSkipped(eventType, result.Topic);
            return;
        }

        var message = new ConsumedEvent(EventEnvelope.ReadEventId(payload), eventType, result.Topic, result.Message.Key, payload);
        await handler.HandleAsync(message, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to consume from Kafka; will retry on the next poll.")]
    private partial void LogConsumeFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to process message from {Topic} (key {Key}), attempt {Attempt}/{MaxAttempts}; offset not committed, will be redelivered after backoff.")]
    private partial void LogProcessingFailed(Exception exception, string topic, string key, int attempt, int maxAttempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Message from {Topic} (key {Key}) dead-lettered after {Attempts} failed attempts.")]
    private partial void LogDeadLettered(Exception exception, string topic, string key, int attempts);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Failed to dead-letter message from {Topic} (key {Key}); offset not committed, will retry.")]
    private partial void LogDeadLetterPublishFailed(Exception exception, string topic, string key);

    [LoggerMessage(Level = LogLevel.Error, Message = "Message from {Topic} (key {Key}) was processed but its offset commit failed; not counted as a processing attempt, will be redelivered (no-op via eventId dedupe).")]
    private partial void LogCommitFailed(Exception exception, string topic, string key);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Failed to seek back to a failed message from {Topic} (key {Key}); it may not be retried as intended.")]
    private partial void LogSeekFailed(Exception exception, string topic, string key);

    [LoggerMessage(Level = LogLevel.Debug, Message = "No handler for {EventType} on {Topic}; committed without action.")]
    private partial void LogUnhandledTypeSkipped(string eventType, string topic);
}
