using System.Globalization;
using System.Text.Json;
using Payment.Domain;

namespace Payment.Application;

// Envelopes for the events Payment publishes (docs/06 envelope rules,
// docs/api/events/schemas/payment.*.v1.json). correlationId is the orderId;
// causationId is the command (charge-payment, refund-payment) the event
// answers (docs/07 "Orchestration").
public static class PaymentEvents
{
    public const string SucceededType = "payment.succeeded";
    public const string FailedType = "payment.failed";
    public const string RefundedType = "payment.refunded";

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

    // The answer to every refund-payment, including "nothing to refund" -
    // the orchestrator waits for it to finish compensating. paymentId only
    // when money actually went back (payment.refunded schema).
    public static PendingEvent Refunded(Guid orderId, OrderPayment? refunded, Guid causationId, DateTimeOffset now) =>
        refunded is null
            ? Build(RefundedType, orderId, causationId, now, new { orderId, outcome = "NothingToRefund" })
            : Build(RefundedType, orderId, causationId, now, new { orderId, outcome = "Refunded", paymentId = refunded.Id });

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
