namespace Inventory.Domain;

// Outcome of Reservation.TryReserve: exactly one of the two is set - a
// Reservation (all items reserved) or the non-empty Shortages list (nothing
// reserved). A shortage is an expected business outcome (FR-INV-03), not an
// exception.
public sealed record ReservationAttempt(Reservation? Reservation, IReadOnlyList<StockShortage> Shortages);
