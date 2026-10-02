using BuildingBlocks.Messaging;
using Order.Application;
using Microsoft.Extensions.Logging;

namespace Order.Infrastructure;

// reservation.created / reservation.rejected from inventory.reservation.v1
// (docs/07). Registered under both event types; KafkaConsumerService has
// already picked it by eventType, so the type on the message says which.
// Public: unit-tested directly.
public sealed partial class ReservationOutcomeMessageHandler(
    ReservationOutcomeHandler handler,
    ILogger<ReservationOutcomeMessageHandler> logger) : IMessageHandler
{
    public const string ReservedEventType = "reservation.created";
    public const string RejectedEventType = "reservation.rejected";

    public async Task HandleAsync(ConsumedEvent message, CancellationToken cancellationToken)
    {
        var (eventId, orderId) = SagaEventParser.ReadIds(message.Payload);
        var result = message.EventType switch
        {
            ReservedEventType => await handler.HandleReservedAsync(eventId, orderId, cancellationToken),
            RejectedEventType => await handler.HandleRejectedAsync(eventId, orderId, cancellationToken),
            _ => throw new InvalidOperationException($"Unexpected event type {message.EventType} for this handler."),
        };

        switch (result.Status)
        {
            case TransitionStatus.NotAllowed:
                LogIgnored(message.EventType, orderId, result.Order!.Status);
                break;
            case TransitionStatus.NotFound:
                LogUnknownOrder(message.EventType, orderId);
                break;
            case TransitionStatus.Applied:
            case TransitionStatus.AlreadyInState:
            case TransitionStatus.Duplicate:
            default:
                break;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{EventType} for order {OrderId} ignored: order is {Status} (docs/07 races).")]
    private partial void LogIgnored(string eventType, Guid orderId, Order.Domain.OrderStatus status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{EventType} refers to unknown order {OrderId}; ignored.")]
    private partial void LogUnknownOrder(string eventType, Guid orderId);
}
