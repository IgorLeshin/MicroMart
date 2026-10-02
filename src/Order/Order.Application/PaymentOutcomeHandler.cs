using Order.Domain;

namespace Order.Application;

// docs/07: what Payment did with the charge for an order.
// payment.succeeded -> Paid (publishes nothing - order.paid has no consumer);
// payment.failed -> Cancelled (PaymentFailed) + order.cancelled, so
// Inventory releases the reservation. In any other status the event is
// ignored: if the deadline or the customer cancelled first, Payment refunds
// on that order.cancelled (docs/07 races).
public sealed class PaymentOutcomeHandler(OrderTransitionRunner runner)
{
    public Task<TransitionResult> HandleSucceededAsync(Guid eventId, Guid orderId, CancellationToken cancellationToken = default) =>
        runner.RunAsync(orderId, eventId, order => order.MarkPaid(), eventWhenApplied: null, cancellationToken);

    public Task<TransitionResult> HandleFailedAsync(Guid eventId, Guid orderId, CancellationToken cancellationToken = default) =>
        runner.RunAsync(
            orderId,
            eventId,
            order => order.Cancel(CancellationReason.PaymentFailed),
            (order, now) => OrderEvents.Cancelled(order, eventId, now),
            cancellationToken);
}
