namespace Order.Application;

public sealed class ListOrdersHandler(IOrderRepository repository)
{
    // FR-ORD-03: without AllUsers only the caller's own orders, whatever the
    // role. FR-ORD-08: AllUsers is admin-only - null for anyone else, which
    // the Api renders as 403 rather than quietly narrowing to "mine".
    public async Task<OrderPage?> HandleAsync(OrderCaller caller, ListOrdersQuery query, CancellationToken cancellationToken = default)
    {
        if (query.AllUsers && !caller.IsAdmin)
        {
            return null;
        }

        var userId = query.AllUsers ? (Guid?)null : caller.UserId;
        return await repository.ListAsync(userId, query.Status, query.Page, query.PageSize, cancellationToken);
    }
}
