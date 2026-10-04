using Order.Domain;

namespace Order.Application;

// AllUsers is listOrders scope=all (FR-ORD-08), admin only.
public sealed record ListOrdersQuery(int Page = 1, int PageSize = 20, OrderStatus? Status = null, bool AllUsers = false);
