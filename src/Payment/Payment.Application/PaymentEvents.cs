using System.Globalization;
using System.Text.Json;
using Payment.Domain;

namespace Payment.Application;

// Envelopes for the events Payment publishes (docs/06 envelope rules,
// docs/api/events/schemas/payment.*.v1.json). correlationId is the orderId;
// causationId is the order.confirmed that asked for the charge (docs/07).
// Nothing is published for a refund: payment.refunded has no consumer
// (docs/07, YAGNI).
public static class PaymentEvents
{
    public const string SucceededType = "payment.succeeded";
    public const string FailedType = "payment.failed";

    private const string Producer = "payment-service";

    public static PendingEvent For(OrderPayment payment, Guid causationId, DateTimeOffset now) => payment.Status switch
    {
        PaymentStatus.Succeeded => Build(SucceededType, payment.OrderId, causationId, now, new
        {
            orderId = payment.OrderId,
            paymentId = payment.Id,
            amount = new
            {
                amount = payment.Amount.Amount.ToString("F2", CultureInfo.InvariantCulture),
                currency = payment.Amount.Currency,
            },
        }),
        PaymentStatus.Failed => Build(FailedType, payment.OrderId, causationId, now, new
        {
            orderId = payment.OrderId,
            paymentId = payment.Id,
            reason = payment.FailureReason!.Value.ToString(),
        }),
        _ => throw new InvalidOperationException($"No event for a {payment.Status} payment."),
    };

    private static PendingEvent Build(string eventType, Guid orderId, Guid causationId, DateTimeOffset now, object data)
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
