using System.Diagnostics;
using System.Text;
using BuildingBlocks.Observability;
using Confluent.Kafka;
using Inventory.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Inventory.Infrastructure;

// FR-INV-04/NFR-ARC-04: consumes orders.order.v1 and decrements stock per
// item. Confluent.Kafka's IConsumer.Consume is blocking (no async API), so
// the whole loop runs on a dedicated thread via Task.Run, same as the
// documented pattern for this client - not a PeriodicTimer poll like
// Order.Infrastructure.OutboxRelayService, because this waits on the broker,
// not on a fixed interval.
//
// Auto-commit is disabled: the Kafka offset is only committed after
// ApplyOrderCreatedHandler's DB transaction (dedupe + decrement) has
// committed, or after the message has been dead-lettered. A crash between
// either of those and the commit never loses stock accuracy - the worst case
// is redelivery, which IStockRepository.ApplyOrderCreatedAsync's eventId
// dedupe already makes a no-op (NFR-ARC-04).
//
// docs/06 "Доставка и потребители" (фаза 4): up to KafkaRetryPolicy.MaxAttempts
// attempts with exponential backoff (KafkaRetryPolicy), then the payload is
// forwarded as-is to DeadLetterTopic and the offset is committed so
// consumption moves on - a poison message no longer blocks the partition
// forever like it did before phase 4.
public sealed partial class OrderCreatedConsumerService(
    IConsumer<string, string> consumer,
    IServiceScopeFactory scopeFactory,
    IDeadLetterPublisher deadLetterPublisher,
    ILogger<OrderCreatedConsumerService> logger) : BackgroundService
{
    private const string Topic = "orders.order.v1";

    // docs/06: "<топик>.dlq".
    private const string DeadLetterTopic = "orders.order.v1.dlq";

    // docs/04 "OpenTelemetry": Confluent.Kafka has no OTel instrumentation of
    // its own, so this manually creates the "<topic> process" span
    // (NFR-OBS-02), parented to the producer's span via the traceparent
    // header (BuildingBlocks.Observability.KafkaTraceContext) - registered
    // with the SDK via AddMicroMartObservability's configureTracing callback
    // in Inventory.Api/Program.cs (tracing.AddSource).
    private static readonly ActivitySource ActivitySource = new("Inventory.Infrastructure.Kafka");

    // Attempt count per (partition, offset) - in-memory only, reset on
    // process restart (same accepted-risk shape as the rest of this
    // consumer's state, see the class comment above). Consume() advances the
    // fetch position on every call regardless of commit, so
    // HandleProcessingFailure must explicitly Seek back to a failed
    // message's offset for the next Consume() to return that SAME message
    // again - without it, the message would just be skipped, not retried.
    // With that Seek, this dictionary only ever holds entries for messages
    // currently stuck - normally zero.
    private readonly Dictionary<TopicPartitionOffset, int> attempts = new();

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.Run(() => RunLoop(stoppingToken), stoppingToken);

    private void RunLoop(CancellationToken stoppingToken)
    {
        consumer.Subscribe(Topic);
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
                    ProcessAsync(result.Message.Value, result.Message.Headers, stoppingToken).GetAwaiter().GetResult();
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
                    // ProcessAsync already succeeded - the DB side effect
                    // (ApplyOrderCreatedHandler's transaction) is committed,
                    // only this offset commit failed. Redelivery is safe
                    // (eventId dedupe makes it a no-op, NFR-ARC-04), so seek
                    // back to force it, but do NOT run this through
                    // HandleProcessingFailure: that budget/DLQ path is for
                    // processing failures, and counting a commit hiccup
                    // against it could eventually dead-letter a message that
                    // was, in fact, already applied successfully.
                    LogCommitFailed(ex, result.Message.Key);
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
        var attempt = attempts.GetValueOrDefault(result.TopicPartitionOffset) + 1;
        attempts[result.TopicPartitionOffset] = attempt;

        if (attempt < KafkaRetryPolicy.MaxAttempts)
        {
            LogProcessingFailed(error, result.Message.Key, attempt, KafkaRetryPolicy.MaxAttempts);
            // Not committing alone does NOT redeliver this message: Consume()
            // advances the client's local fetch position on every call
            // regardless of whether Commit() was ever called - that position
            // only resets to the last committed offset across a
            // restart/rebalance, not on the next poll of a still-running
            // consumer. Seek is what actually makes the next Consume() return
            // this same offset again.
            TrySeek(result);
            Wait(KafkaRetryPolicy.GetBackoffDelay(attempt), stoppingToken);
            return;
        }

        try
        {
            var headers = DeadLetterHeaders.Build(Topic, attempt, error);
            deadLetterPublisher.PublishAsync(DeadLetterTopic, result.Message.Key, result.Message.Value, headers, stoppingToken)
                .GetAwaiter().GetResult();
            KafkaDeadLetterMetrics.DeadLettered.Add(1, new KeyValuePair<string, object?>("topic", Topic));
            LogDeadLettered(error, result.Message.Key, attempt);

            consumer.Commit(result);
            attempts.Remove(result.TopicPartitionOffset);
        }
        catch (Exception dlqError) when (dlqError is not OperationCanceledException)
        {
            // The dead-letter publish itself failed (e.g. broker down) - seek
            // back (see above) and do not commit, so the message is actually
            // redelivered and this branch is retried. attempt already sits at
            // MaxAttempts, so the next redelivery takes this same path again
            // rather than restarting the exponential backoff.
            TrySeek(result);
            LogDeadLetterPublishFailed(dlqError, result.Message.Key);
            Wait(KafkaRetryPolicy.DeadLetterPublishRetryDelay, stoppingToken);
        }
    }

    // Seek() itself can throw (e.g. KafkaException if the partition was
    // revoked by a rebalance mid-retry) - every call site here is already
    // reacting to a failure, so a second failure from Seek must not also
    // crash RunLoop (its only enclosing frame is a finally that closes the
    // consumer, not a catch): that would take down consumption of every
    // other order.created message, not just this one. Worst case on a Seek
    // failure is this one message isn't redelivered as intended - logged as
    // Critical so it's not silently lost from view.
    private void TrySeek(ConsumeResult<string, string> result)
    {
        try
        {
            consumer.Seek(result.TopicPartitionOffset);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogSeekFailed(ex, result.Message.Key);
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
            // Shutdown during backoff - the outer loop's IsCancellationRequested
            // check ends it on the next iteration.
        }
    }

    private async Task ProcessAsync(string payload, Headers? headers, CancellationToken cancellationToken)
    {
        var parentContext = KafkaTraceContext.ExtractParentContext(name =>
            headers is not null && headers.TryGetLastBytes(name, out var bytes) ? Encoding.UTF8.GetString(bytes) : null);
        using var activity = ActivitySource.StartActivity($"{Topic} process", ActivityKind.Consumer, parentContext ?? default);
        activity?.SetTag("messaging.system", "kafka");
        activity?.SetTag("messaging.destination.name", Topic);

        var command = OrderCreatedEventParser.Parse(payload);

        using var scope = scopeFactory.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<ApplyOrderCreatedHandler>();
        var result = await handler.HandleAsync(command, cancellationToken);

        if (result.WasDuplicate)
        {
            LogDuplicateSkipped(command.EventId);
            return;
        }

        foreach (var item in result.Items)
        {
            switch (item.Outcome)
            {
                case StockDecreaseOutcome.Shortage:
                    LogShortage(command.OrderId, item.ProductId);
                    break;
                case StockDecreaseOutcome.UnknownProduct:
                    LogUnknownProduct(command.OrderId, item.ProductId);
                    break;
                case StockDecreaseOutcome.Applied:
                default:
                    break;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to consume from orders.order.v1; will retry on the next poll.")]
    private partial void LogConsumeFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to process order.created (key {Key}), attempt {Attempt}/{MaxAttempts}; offset not committed, will be redelivered after backoff.")]
    private partial void LogProcessingFailed(Exception exception, string key, int attempt, int maxAttempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "order.created (key {Key}) dead-lettered to orders.order.v1.dlq after {Attempts} failed attempts.")]
    private partial void LogDeadLettered(Exception exception, string key, int attempts);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Failed to publish dead-lettered order.created (key {Key}) to orders.order.v1.dlq; offset not committed, will retry.")]
    private partial void LogDeadLetterPublishFailed(Exception exception, string key);

    [LoggerMessage(Level = LogLevel.Error, Message = "order.created (key {Key}) was processed successfully but its offset commit failed; not counted as a processing attempt, will be redelivered (safe no-op via eventId dedupe).")]
    private partial void LogCommitFailed(Exception exception, string key);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Failed to seek back to a failed order.created (key {Key}) for redelivery; it may not be retried as intended.")]
    private partial void LogSeekFailed(Exception exception, string key);

    [LoggerMessage(Level = LogLevel.Debug, Message = "order.created {EventId} already processed; skipping (at-least-once redelivery).")]
    private partial void LogDuplicateSkipped(Guid eventId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stock shortage for product {ProductId} while applying order {OrderId}; clamped to zero, order not blocked (FR-INV-04).")]
    private partial void LogShortage(Guid orderId, Guid productId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderId} referenced product {ProductId}, which has no stock record; nothing to decrement.")]
    private partial void LogUnknownProduct(Guid orderId, Guid productId);
}
