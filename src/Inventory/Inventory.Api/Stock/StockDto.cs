namespace Inventory.Api.Stock;

public sealed record StockDto(Guid ProductId, int Quantity, DateTimeOffset UpdatedAt);
