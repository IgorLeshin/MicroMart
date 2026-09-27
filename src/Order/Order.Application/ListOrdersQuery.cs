namespace Order.Application;

public sealed record ListOrdersQuery(int Page = 1, int PageSize = 20);
