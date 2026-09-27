namespace Basket.Api;

public sealed record BasketItemDto(Guid ProductId, int Quantity, string? ProductName, MoneyDto? UnitPrice, bool IsAvailable);
