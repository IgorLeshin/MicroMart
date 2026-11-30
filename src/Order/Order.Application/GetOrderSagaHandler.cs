using Order.Domain;

namespace Order.Application;

// getOrderSaga (admin only - enforced by the endpoint, order.openapi.yaml):
// where an order's saga stands, in one place (docs/07 "Orchestration").
public sealed class GetOrderSagaHandler(IOrderRepository repository)
{
    public Task<OrderSaga?> HandleAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        repository.GetSagaAsync(orderId, cancellationToken);
}
