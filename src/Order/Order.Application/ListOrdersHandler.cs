namespace Order.Application;

public sealed class ListOrdersHandler(IOrderRepository repository)
{
    // FR-ORD-03: only ever the caller's own orders - there is no way to
    // address anyone else's, same structural isolation as Basket.
    public Task<OrderPage> HandleAsync(Guid userId, ListOrdersQuery query, CancellationToken cancellationToken = default) =>
        repository.ListByUserIdAsync(userId, query.Page, query.PageSize, cancellationToken);
}
