namespace Inventory.Application;

// From a consumed release-reservation (docs/api/events/schemas/release-reservation.v1.json).
public sealed record ReleaseReservationCommand(Guid EventId, Guid OrderId);
