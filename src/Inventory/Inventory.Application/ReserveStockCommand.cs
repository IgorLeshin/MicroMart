using Inventory.Domain;

namespace Inventory.Application;

// From a consumed reserve-stock (docs/api/events/schemas/reserve-stock.v1.json).
// EventId is the dedupe key (NFR-ARC-04) and the causationId of the event
// this produces; OrderId keys the reservation.
public sealed record ReserveStockCommand(Guid EventId, Guid OrderId, IReadOnlyList<ReservationItem> Items);
