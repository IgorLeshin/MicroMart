using Order.Domain;

namespace Order.Application;

// FR-ORD-06 (cancelOrder): the owner or an admin cancels from Created,
// Confirmed or Paid; the saga sends release-reservation and, once stock was
// reserved, refund-payment (docs/07). Repeating it on a cancelled order is
// not an error (200, nothing sent); a Completed order cannot be cancelled
// (409).
public sealed class CancelOrderHandler(IOrderRepository repository, OrderTransitionRunner runner)
{
    public async Task<TransitionResult> HandleAsync(OrderCaller caller, Guid orderId, CancellationToken cancellationToken = default)
    {
        // Visibility first, same rule as getOrderById (FR-IDN-03): another
        // customer gets NotFound, never a hint that the id exists.
        var visible = await repository.GetByIdAsync(orderId, cancellationToken);
        if (visible is null || (!caller.IsAdmin && visible.UserId != caller.UserId))
        {
            return TransitionResult.NotFound;
        }

        return await runner.RunAsync(
            orderId,
            sourceEventId: null,
            (order, saga, now) => SagaSteps.OnOrder(order, saga, o => o.Cancel(CancellationReason.CustomerRequest), s => s.Cancel(now)),
            cancellationToken);
    }
}
