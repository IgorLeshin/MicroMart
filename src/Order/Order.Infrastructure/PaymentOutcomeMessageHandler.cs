using BuildingBlocks.Messaging;
using Microsoft.Extensions.Logging;
using Order.Application;

namespace Order.Infrastructure;

// Payment's replies from payments.payment.v1 (docs/07 "Orchestration"):
// payment.succeeded / failed answer charge-payment, payment.refunded
// answers refund-payment. Same shape as ReservationOutcomeMessageHandler.
// Public: unit-tested directly.
public sealed class PaymentOutcomeMessageHandler(
    PaymentOutcomeHandler handler,
    ILogger<PaymentOutcomeMessageHandler> logger) : IMessageHandler
{
    public const string SucceededEventType = "payment.succeeded";
    public const string FailedEventType = "payment.failed";
    public const string RefundedEventType = "payment.refunded";

    public async Task HandleAsync(ConsumedEvent message, CancellationToken cancellationToken)
    {
        var (eventId, orderId) = SagaEventParser.ReadIds(message.Payload);
        var result = message.EventType switch
        {
            SucceededEventType => await handler.HandleSucceededAsync(eventId, orderId, cancellationToken),
            FailedEventType => await handler.HandleFailedAsync(eventId, orderId, cancellationToken),
            RefundedEventType => await handler.HandleRefundedAsync(eventId, orderId, cancellationToken),
            _ => throw new InvalidOperationException("Unexpected event type for this handler (registration bug)."),
        };

        SagaReplyLog.Outcome(logger, message.EventType, orderId, result);
    }
}
