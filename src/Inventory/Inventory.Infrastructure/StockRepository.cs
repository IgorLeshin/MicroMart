using BuildingBlocks.Messaging;
using Inventory.Application;
using Inventory.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure;

public sealed class StockRepository(InventoryDbContext context) : IStockRepository
{
    public Task<Stock?> GetByProductIdAsync(Guid productId, CancellationToken cancellationToken) =>
        context.Stocks.AsNoTracking().SingleOrDefaultAsync(s => s.ProductId == productId, cancellationToken);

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

    public async Task<ApplyOrderCreatedResult> ApplyOrderCreatedAsync(
        Guid eventId, IReadOnlyList<OrderCreatedItem> items, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // NFR-ARC-04: dedupe on eventId - a redelivered order.created is a
        // full no-op, checked before touching any Stock row.
        var alreadyProcessed = await context.ProcessedMessages
            .AsNoTracking()
            .AnyAsync(m => m.EventId == eventId, cancellationToken);
        if (alreadyProcessed)
        {
            return new ApplyOrderCreatedResult(WasDuplicate: true, Items: []);
        }

        var productIds = items.Select(i => i.ProductId).Distinct().ToList();
        var stocks = await context.Stocks
            .Where(s => productIds.Contains(s.ProductId))
            .ToDictionaryAsync(s => s.ProductId, cancellationToken);

        var results = new List<OrderCreatedItemResult>(items.Count);
        foreach (var item in items)
        {
            if (!stocks.TryGetValue(item.ProductId, out var stock))
            {
                // ADR-0013: Inventory never validates productId against
                // Catalog and ordering an item Inventory never tracked is not
                // an error - there is simply nothing to decrement.
                results.Add(new OrderCreatedItemResult(item.ProductId, StockDecreaseOutcome.UnknownProduct));
                continue;
            }

            var isShortage = stock.Decrease(item.Quantity, now);
            results.Add(new OrderCreatedItemResult(item.ProductId, isShortage ? StockDecreaseOutcome.Shortage : StockDecreaseOutcome.Applied));
        }

        // Same transaction as every Stock decrement above (one SaveChanges) -
        // a crash here would otherwise let the next redelivery decrement
        // again, which is exactly what NFR-ARC-04 rules out.
        context.ProcessedMessages.Add(new ProcessedMessage { EventId = eventId, ProcessedAt = now });
        await context.SaveChangesAsync(cancellationToken);

        return new ApplyOrderCreatedResult(WasDuplicate: false, Items: results);
    }
}
