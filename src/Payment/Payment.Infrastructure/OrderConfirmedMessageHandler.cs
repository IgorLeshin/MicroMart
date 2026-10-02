using BuildingBlocks.Messaging;
using Microsoft.Extensions.Logging;
using Payment.Application;

namespace Payment.Infrastructure;

// FR-PAY-01: order.confirmed -> charge (docs/07). Only knows what the event
// means for Payment; the Kafka loop, retries and DLQ are
// BuildingBlocks.Messaging.KafkaConsumerService's job.
// Public: unit-tested directly (no InternalsVisibleTo in this codebase).
public sealed partial class OrderConfirmedMessageHandler(
    ChargePaymentHandler handler,
    ILogger<OrderConfirmedMessageHandler> logger) : IMessageHandler
{
    public const string EventType = "order.confirmed";

    public async Task HandleAsync(ConsumedEvent message, CancellationToken cancellationToken)
    {
        var command = OrderConfirmedEventParser.Parse(message.Payload);
        var outcome = await handler.HandleAsync(command, cancellationToken);

        switch (outcome)
        {
            case ChargePaymentOutcome.Failed:
                LogFailed(command.OrderId);
                break;
            case ChargePaymentOutcome.AlreadyCharged:
                LogAlreadyCharged(command.OrderId, command.EventId);
                break;
            case ChargePaymentOutcome.Duplicate:
                LogDuplicateSkipped(command.EventId);
                break;
            case ChargePaymentOutcome.Succeeded:
            default:
                break;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Charge for order {OrderId} failed; payment.failed queued.")]
    private partial void LogFailed(Guid orderId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderId} already has a payment; order.confirmed {EventId} ignored.")]
    private partial void LogAlreadyCharged(Guid orderId, Guid eventId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "order.confirmed {EventId} already processed; skipping (at-least-once redelivery).")]
    private partial void LogDuplicateSkipped(Guid eventId);
}
