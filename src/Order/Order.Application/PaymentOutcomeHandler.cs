using Order.Domain;

namespace Order.Application;

// docs/07 "Оркестрация": Payment's replies.
// payment.succeeded -> saga and order Paid;
// payment.failed -> Compensating, order Cancelled (PaymentFailed),
// release-reservation (nothing was charged, nothing to refund);
// payment.refunded -> the payment compensation is confirmed.
// A reply that does not fit the saga state is ignored (docs/07 races).
public sealed class PaymentOutcomeHandler(OrderTransitionRunner runner)
{
    public Task<TransitionResult> HandleSucceededAsync(Guid eventId, Guid orderId, CancellationToken cancellationToken = default) =>
        runner.RunAsync(
            orderId,
            eventId,
            (order, saga, now) => SagaSteps.OnReply(order, saga, s => s.OnPaymentSucceeded(now), o => o.MarkPaid()),
            cancellationToken);

    public Task<TransitionResult> HandleFailedAsync(Guid eventId, Guid orderId, CancellationToken cancellationToken = default) =>
        runner.RunAsync(
            orderId,
            eventId,
            (order, saga, now) => SagaSteps.OnReply(
                order, saga, s => s.OnPaymentFailed(now), o => o.Cancel(CancellationReason.PaymentFailed)),
            cancellationToken);

    public Task<TransitionResult> HandleRefundedAsync(Guid eventId, Guid orderId, CancellationToken cancellationToken = default) =>
        runner.RunAsync(
            orderId,
            eventId,
            (order, saga, now) => SagaSteps.OnReply(order, saga, s => s.OnPaymentRefunded(now)),
            cancellationToken);
}
