namespace Order.Api;

public sealed record OrderDto(Guid Id, Guid UserId, string Status, IReadOnlyList<OrderItemDto> Items, MoneyDto TotalAmount, DateTimeOffset CreatedAt);
