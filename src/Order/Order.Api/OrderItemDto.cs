namespace Order.Api;

public sealed record OrderItemDto(Guid ProductId, string ProductName, int Quantity, MoneyDto UnitPrice);
