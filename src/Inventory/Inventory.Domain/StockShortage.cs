namespace Inventory.Domain;

// FR-INV-03: why a reservation was rejected - becomes one entry of
// reservation.rejected's data.shortages. Available is 0 for a product with
// no stock record.
public sealed record StockShortage(Guid ProductId, int Requested, int Available);
