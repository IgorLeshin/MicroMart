using Order.Domain;

namespace Order.Application;

// docs/07 "Orchestration": Inventory's replies.
// reservation.created -> Charging, order Confirmed, charge-payment;
// reservation.rejected -> Rejected, order Cancelled (OutOfStock);
// reservation.released -> the stock compensation is confirmed.
// A reply that does not fit the saga state is ignored (docs/07 races).
public sealed class ReservationOutcomeHandler(OrderTransitionRunner runner)
{
    public Task<TransitionResult> HandleReservedAsync(Guid eventId, Guid orderId, CancellationToken cancellationToken = default) =>
        runner.RunAsync(
            orderId,
            eventId,
            (order, saga, now) => SagaSteps.OnReply(order, saga, s => s.OnReserved(now), o => o.Confirm()),
            cancellationToken);

    public Task<TransitionResult> HandleRejectedAsync(Guid eventId, Guid orderId, CancellationToken cancellationToken = default) =>
        runner.RunAsync(
            orderId,
            eventId,
            (order, saga, now) => SagaSteps.OnReply(
                order, saga, s => s.OnReservationRejected(now), o => o.Cancel(CancellationReason.OutOfStock)),
            cancellationToken);

    public Task<TransitionResult> HandleReleasedAsync(Guid eventId, Guid orderId, CancellationToken cancellationToken = default) =>
        runner.RunAsync(
            orderId,
            eventId,
            (order, saga, now) => SagaSteps.OnReply(order, saga, s => s.OnReservationReleased(now)),
            cancellationToken);
}
