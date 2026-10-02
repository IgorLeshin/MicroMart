namespace Inventory.Application;

// From a consumed order.cancelled (docs/api/events/schemas/order.cancelled.v1.json).
public sealed record ReleaseReservationCommand(Guid EventId, Guid OrderId);
