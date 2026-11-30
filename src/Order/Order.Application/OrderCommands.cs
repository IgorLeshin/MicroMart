using System.Globalization;
using System.Text.Json;
using Order.Domain;

namespace Order.Application;

// Envelopes for the commands the saga orchestrator sends (docs/06 "Commands
// (Kafka)", docs/api/events/schemas/<command>.v1.json). Same envelope as
// events: correlationId is the orderId; causationId is the eventId of the
// reply that advanced the saga, or null when an HTTP call or the deadline
// timer did (ADR-0022).
public static class OrderCommands
{
    public const string ReserveStockType = "reserve-stock";
    public const string ChargePaymentType = "charge-payment";
    public const string ReleaseReservationType = "release-reservation";
    public const string RefundPaymentType = "refund-payment";

    private const string Producer = "order-service";

    public static PendingEvent Build(SagaCommand command, CustomerOrder order, Guid? causationId, DateTimeOffset now) => command switch
    {
        SagaCommand.ReserveStock => Envelope(ReserveStockType, order.Id, causationId, now, new
        {
            orderId = order.Id,
            items = order.Items.Select(i => new { productId = i.ProductId, quantity = i.Quantity }),
        }),
        SagaCommand.ChargePayment => Envelope(ChargePaymentType, order.Id, causationId, now, new
        {
            orderId = order.Id,
            userId = order.UserId,
            totalAmount = new
            {
                amount = order.TotalAmount.Amount.ToString("F2", CultureInfo.InvariantCulture),
                currency = order.TotalAmount.Currency,
            },
        }),
        SagaCommand.ReleaseReservation => Envelope(ReleaseReservationType, order.Id, causationId, now, new { orderId = order.Id }),
        SagaCommand.RefundPayment => Envelope(RefundPaymentType, order.Id, causationId, now, new { orderId = order.Id }),
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, "Unknown saga command."),
    };

    private static PendingEvent Envelope(string type, Guid orderId, Guid? causationId, DateTimeOffset now, object data)
    {
        var eventId = Guid.CreateVersion7(now);
        var payload = JsonSerializer.Serialize(new
        {
            eventId,
            eventType = type,
            eventVersion = 1,
            occurredAt = now,
            producer = Producer,
            correlationId = orderId,
            causationId,
            data,
        });

        return new PendingEvent(eventId, type, orderId.ToString("D", CultureInfo.InvariantCulture), payload);
    }
}
