namespace Inventory.Application;

public sealed record OrderCreatedItemResult(Guid ProductId, StockDecreaseOutcome Outcome);

// WasDuplicate true means Items is empty - a replayed eventId (NFR-ARC-04) is
// a full no-op, stock is not touched a second time.
public sealed record ApplyOrderCreatedResult(bool WasDuplicate, IReadOnlyList<OrderCreatedItemResult> Items);
