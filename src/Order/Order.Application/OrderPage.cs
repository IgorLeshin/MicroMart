using Order.Domain;

namespace Order.Application;

public sealed record OrderPage(IReadOnlyList<CustomerOrder> Items, int Page, int PageSize, int Total);
