using BuildingBlocks.Messaging;
using Microsoft.Extensions.Logging;
using Order.Application;

namespace Order.Infrastructure;

// payment.succeeded / payment.failed from payments.payment.v1 (docs/07).
// Same shape as ReservationOutcomeMessageHandler: registered under both
// event types, the type on the message says which. Public: unit-tested directly.
public sealed partial class PaymentOutcomeMessageHandler(
    PaymentOutcomeHandler handler,
    ILogger<PaymentOutcomeMessageHandler> logger) : IMessageHandler
{
    public const string SucceededEventType = "payment.succeeded";
    public const string FailedEventType = "payment.failed";

    public async Task HandleAsync(ConsumedEvent message, CancellationToken cancellationToken)
    {
        var (eventId, orderId) = SagaEventParser.ReadIds(message.Payload);
        var result = message.EventType switch
        {
            SucceededEventType => await handler.HandleSucceededAsync(eventId, orderId, cancellationToken),
            FailedEventType => await handler.HandleFailedAsync(eventId, orderId, cancellationToken),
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
