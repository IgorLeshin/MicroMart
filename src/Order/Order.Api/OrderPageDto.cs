namespace Order.Api;

public sealed record OrderPageDto(IReadOnlyList<OrderDto> Items, int Page, int PageSize, int Total);
