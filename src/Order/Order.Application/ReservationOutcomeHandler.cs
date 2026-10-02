using Order.Domain;

namespace Order.Application;

// docs/07: what Inventory decided about the stock of an order.
// reservation.created -> Confirmed + order.confirmed (Payment charges);
// reservation.rejected -> Cancelled (OutOfStock) + order.cancelled.
// In any other status the event is ignored (docs/07 races).
public sealed class ReservationOutcomeHandler(OrderTransitionRunner runner)
{
    public Task<TransitionResult> HandleReservedAsync(Guid eventId, Guid orderId, CancellationToken cancellationToken = default) =>
        runner.RunAsync(
            orderId,
            eventId,
            order => order.Confirm(),
            (order, now) => OrderEvents.Confirmed(order, eventId, now),
            cancellationToken);

    public Task<TransitionResult> HandleRejectedAsync(Guid eventId, Guid orderId, CancellationToken cancellationToken = default) =>
        runner.RunAsync(
            orderId,
            eventId,
            order => order.Cancel(CancellationReason.OutOfStock),
            (order, now) => OrderEvents.Cancelled(order, eventId, now),
            cancellationToken);
}
