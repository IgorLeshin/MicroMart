using Order.Domain;

namespace Order.Application;

public sealed class GetOrderByIdHandler(IOrderRepository repository)
{
    // Null both when the id doesn't exist and when a customer asks for
    // another user's order (FR-IDN-03) - the Api layer renders both as 404,
    // so this never confirms that someone else's order id is valid. An admin
    // reads any order (FR-ORD-08).
    public async Task<CustomerOrder?> HandleAsync(OrderCaller caller, Guid orderId, CancellationToken cancellationToken = default)
    {
        var order = await repository.GetByIdAsync(orderId, cancellationToken);
        return order is not null && (caller.IsAdmin || order.UserId == caller.UserId) ? order : null;
    }
}
