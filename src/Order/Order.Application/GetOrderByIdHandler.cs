using Order.Domain;

namespace Order.Application;

public sealed class GetOrderByIdHandler(IOrderRepository repository)
{
    // Null both when the id doesn't exist and when it belongs to another
    // user (FR-IDN-03) - the Api layer renders both as 404, so this never
    // confirms that someone else's order id is valid.
    public async Task<CustomerOrder?> HandleAsync(Guid userId, Guid orderId, CancellationToken cancellationToken = default)
    {
        var order = await repository.GetByIdAsync(orderId, cancellationToken);
        return order is not null && order.UserId == userId ? order : null;
    }
}
