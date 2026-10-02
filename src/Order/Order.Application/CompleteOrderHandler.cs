namespace Order.Application;

// FR-ORD-05 (completeOrder, admin only - enforced by the endpoint): Paid ->
// Completed; the saga ends in Completed and sends nothing (docs/07).
public sealed class CompleteOrderHandler(OrderTransitionRunner runner)
{
    public Task<TransitionResult> HandleAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        runner.RunAsync(
            orderId,
            sourceEventId: null,
            (order, saga, now) => SagaSteps.OnOrder(order, saga, o => o.Complete(), s => s.Complete(now)),
            cancellationToken);
}
