using Inventory.Application;
using Inventory.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure;

public sealed class StockRepository(InventoryDbContext context) : IStockRepository
{
    public Task<Stock?> GetByProductIdAsync(Guid productId, CancellationToken cancellationToken) =>
        context.Stocks.AsNoTracking().SingleOrDefaultAsync(s => s.ProductId == productId, cancellationToken);

    // One query (product_id = ANY(@ids)) on the primary key.
    public async Task<IReadOnlyList<Stock>> GetByProductIdsAsync(
        IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken) =>
        await context.Stocks.AsNoTracking().Where(s => productIds.Contains(s.ProductId)).ToListAsync(cancellationToken);

    public async Task<Stock> SetAsync(Guid productId, int quantity, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Tracked, not AsNoTracking: an existing row is mutated in place via
        // Stock.Set, same reasoning as Catalog.Infrastructure.ProductRepository's
        // UpdateAsync/SetVisibilityAsync.
        var stock = await context.Stocks.SingleOrDefaultAsync(s => s.ProductId == productId, cancellationToken);
        if (stock is null)
        {
            stock = Stock.Create(productId, quantity, now);
            context.Stocks.Add(stock);
        }
        else
        {
            stock.Set(quantity, now);
        }

        await context.SaveChangesAsync(cancellationToken);
        return stock;
    }
}
