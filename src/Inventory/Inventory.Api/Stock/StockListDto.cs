namespace Inventory.Api.Stock;

public sealed record StockListDto(IReadOnlyList<StockDto> Items);
