using BuildingBlocks.Messaging;
using Inventory.Application;
using Microsoft.Extensions.Logging;

namespace Inventory.Infrastructure;

// FR-INV-04: order.created -> decrement stock per item (reservations replace
// this in phase 6, docs/07-order-saga.md). This was the body of
// OrderCreatedConsumerService.ProcessAsync until the Kafka loop moved to
// BuildingBlocks.Messaging.KafkaConsumerService - this class now only knows
// what order.created means for Inventory, not how Kafka delivers it.
// Public: unit-tested directly (no InternalsVisibleTo in this codebase).
public sealed partial class OrderCreatedMessageHandler(
    ApplyOrderCreatedHandler handler,
    ILogger<OrderCreatedMessageHandler> logger) : IMessageHandler
{
    public const string EventType = "order.created";

    public async Task HandleAsync(ConsumedEvent message, CancellationToken cancellationToken)
    {
        var command = OrderCreatedEventParser.Parse(message.Payload);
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

    [LoggerMessage(Level = LogLevel.Debug, Message = "order.created {EventId} already processed; skipping (at-least-once redelivery).")]
    private partial void LogDuplicateSkipped(Guid eventId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stock shortage for product {ProductId} while applying order {OrderId}; clamped to zero, order not blocked (FR-INV-04).")]
    private partial void LogShortage(Guid orderId, Guid productId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderId} referenced product {ProductId}, which has no stock record; nothing to decrement.")]
    private partial void LogUnknownProduct(Guid orderId, Guid productId);
}
