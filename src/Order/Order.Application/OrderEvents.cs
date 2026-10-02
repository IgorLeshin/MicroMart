using System.Globalization;
using System.Text.Json;
using Order.Domain;

namespace Order.Application;

// Envelopes for everything Order publishes (docs/06 envelope rules,
// docs/api/events/schemas/order.*.v1.json). correlationId is the orderId for
// every event of the saga; causationId is the eventId of the event that
// caused this one, or null when an HTTP call or the deadline timer did.
public static class OrderEvents
{
    public const string CreatedType = "order.created";
    public const string ConfirmedType = "order.confirmed";
    public const string CancelledType = "order.cancelled";

    private const string Producer = "order-service";

    public static PendingEvent Created(CustomerOrder order, DateTimeOffset now) =>
        Build(CreatedType, order.Id, causationId: null, now, new
        {
            orderId = order.Id,
            userId = order.UserId,
            items = order.Items.Select(i => new { productId = i.ProductId, quantity = i.Quantity }),
        });

    public static PendingEvent Confirmed(CustomerOrder order, Guid causationId, DateTimeOffset now) =>
        Build(ConfirmedType, order.Id, causationId, now, new
        {
            orderId = order.Id,
            userId = order.UserId,
            totalAmount = new
            {
                amount = order.TotalAmount.Amount.ToString("F2", CultureInfo.InvariantCulture),
                currency = order.TotalAmount.Currency,
            },
        });

    public static PendingEvent Cancelled(CustomerOrder order, Guid? causationId, DateTimeOffset now) =>
        Build(CancelledType, order.Id, causationId, now, new
        {
            orderId = order.Id,
            reason = (order.CancellationReason
                ?? throw new InvalidOperationException($"Order {order.Id} is not cancelled.")).ToString(),
        });

    private static PendingEvent Build(string eventType, Guid orderId, Guid? causationId, DateTimeOffset now, object data)
    {
        var eventId = Guid.CreateVersion7(now);
        var payload = JsonSerializer.Serialize(new
        {
            eventId,
            eventType,
            eventVersion = 1,
            occurredAt = now,
            producer = Producer,
            correlationId = orderId,
            causationId,
            data,
        });

        return new PendingEvent(eventId, eventType, orderId.ToString("D", CultureInfo.InvariantCulture), payload);
    }
}
