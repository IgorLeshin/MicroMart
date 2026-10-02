namespace Order.Application;

// FR-ORD-05 (completeOrder, admin only - enforced by the endpoint): Paid ->
// Completed. Publishes nothing (no consumer, docs/07).
public sealed class CompleteOrderHandler(OrderTransitionRunner runner)
{
    public Task<TransitionResult> HandleAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        runner.RunAsync(orderId, sourceEventId: null, order => order.Complete(), eventWhenApplied: null, cancellationToken);
}
