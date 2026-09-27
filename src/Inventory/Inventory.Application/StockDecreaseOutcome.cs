namespace Inventory.Application;

// FR-INV-04: a shortage or an unknown product never blocks the order - the
// caller (Inventory.Infrastructure's Kafka consumer) logs these, it never
// throws or retries because of them.
public enum StockDecreaseOutcome
{
    Applied,

    // Decrease clamped at zero (Inventory.Domain.Stock.Decrease) - the order
    // asked for more than was on hand.
    Shortage,

    // No admin ever set a stock level for this productId (ADR-0013: Inventory
    // does not validate productId against Catalog) - nothing to decrement.
    UnknownProduct,
}
