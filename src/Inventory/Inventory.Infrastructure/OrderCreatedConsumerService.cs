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
// committed. A crash between those two never loses stock accuracy - the
// worst case is redelivery, which IStockRepository.ApplyOrderCreatedAsync's
// eventId dedupe already makes a no-op (NFR-ARC-04). No DLQ/retry-count logic
// yet - 06-api-and-event-conventions.md marks that as out of scope for phase
// 3 ("DLQ handling is monitored in phase 4, not consumed by any service in
// phase 3"); a processing failure here just leaves the offset uncommitted, so
// the same message is retried indefinitely on the next poll.
public sealed partial class OrderCreatedConsumerService(
    IConsumer<string, string> consumer,
    IServiceScopeFactory scopeFactory,
    ILogger<OrderCreatedConsumerService> logger) : BackgroundService
{
    private const string Topic = "orders.order.v1";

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
                    ProcessAsync(result.Message.Value, stoppingToken).GetAwaiter().GetResult();
                    consumer.Commit(result);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    LogProcessingFailed(ex, result.Message.Key);
                }
            }
        }
        finally
        {
            consumer.Close();
        }
    }

    private async Task ProcessAsync(string payload, CancellationToken cancellationToken)
    {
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

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to process order.created (key {Key}); offset not committed, will be redelivered.")]
    private partial void LogProcessingFailed(Exception exception, string key);

    [LoggerMessage(Level = LogLevel.Debug, Message = "order.created {EventId} already processed; skipping (at-least-once redelivery).")]
    private partial void LogDuplicateSkipped(Guid eventId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stock shortage for product {ProductId} while applying order {OrderId}; clamped to zero, order not blocked (FR-INV-04).")]
    private partial void LogShortage(Guid orderId, Guid productId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderId} referenced product {ProductId}, which has no stock record; nothing to decrement.")]
    private partial void LogUnknownProduct(Guid orderId, Guid productId);
}
