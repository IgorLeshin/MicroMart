namespace Inventory.Api.Stock;

public static class StockMappingExtensions
{
    public static StockDto ToDto(this Inventory.Domain.Stock stock) => new(stock.ProductId, stock.Quantity, stock.UpdatedAt);
}
