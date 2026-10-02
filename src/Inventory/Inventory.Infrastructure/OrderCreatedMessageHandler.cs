using BuildingBlocks.Messaging;
using Inventory.Application;
using Microsoft.Extensions.Logging;

namespace Inventory.Infrastructure;

// FR-INV-02/03: order.created -> reserve all items or none (docs/07). Only
// knows what order.created means for Inventory; the Kafka loop, retries and
// DLQ are BuildingBlocks.Messaging.KafkaConsumerService's job.
// Public: unit-tested directly (no InternalsVisibleTo in this codebase).
public sealed partial class OrderCreatedMessageHandler(
    ReserveStockHandler handler,
    ILogger<OrderCreatedMessageHandler> logger) : IMessageHandler
{
    public const string EventType = "order.created";

    public async Task HandleAsync(ConsumedEvent message, CancellationToken cancellationToken)
    {
        var command = OrderCreatedEventParser.Parse(message.Payload);
        var outcome = await handler.HandleAsync(command, cancellationToken);

        switch (outcome)
        {
            case ReserveStockOutcome.Rejected:
                LogRejected(command.OrderId);
                break;
            case ReserveStockOutcome.AlreadyReserved:
                LogAlreadyReserved(command.OrderId, command.EventId);
                break;
            case ReserveStockOutcome.Duplicate:
                LogDuplicateSkipped(command.EventId);
                break;
            case ReserveStockOutcome.Reserved:
            default:
                break;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Not enough stock for order {OrderId}; nothing reserved, reservation.rejected queued (FR-INV-03).")]
    private partial void LogRejected(Guid orderId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderId} already holds a reservation; order.created {EventId} ignored.")]
    private partial void LogAlreadyReserved(Guid orderId, Guid eventId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "order.created {EventId} already processed; skipping (at-least-once redelivery).")]
    private partial void LogDuplicateSkipped(Guid eventId);
}
