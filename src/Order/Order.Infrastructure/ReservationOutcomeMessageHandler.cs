using BuildingBlocks.Messaging;
using Order.Application;
using Microsoft.Extensions.Logging;

namespace Order.Infrastructure;

// Inventory's replies from inventory.reservation.v1 (docs/07 "Orchestration"):
// reservation.created / rejected answer reserve-stock, reservation.released
// answers release-reservation. Registered under each type; KafkaConsumerService
// has already picked it by eventType, so the type on the message says which.
// Public: unit-tested directly.
public sealed class ReservationOutcomeMessageHandler(
    ReservationOutcomeHandler handler,
    ILogger<ReservationOutcomeMessageHandler> logger) : IMessageHandler
{
    public const string ReservedEventType = "reservation.created";
    public const string RejectedEventType = "reservation.rejected";
    public const string ReleasedEventType = "reservation.released";

    public async Task HandleAsync(ConsumedEvent message, CancellationToken cancellationToken)
    {
        var (eventId, orderId) = SagaEventParser.ReadIds(message.Payload);
        var result = message.EventType switch
        {
            ReservedEventType => await handler.HandleReservedAsync(eventId, orderId, cancellationToken),
            RejectedEventType => await handler.HandleRejectedAsync(eventId, orderId, cancellationToken),
            ReleasedEventType => await handler.HandleReleasedAsync(eventId, orderId, cancellationToken),
            _ => throw new InvalidOperationException("Unexpected event type for this handler (registration bug)."),
        };

        SagaReplyLog.Outcome(logger, message.EventType, orderId, result);
    }
}
