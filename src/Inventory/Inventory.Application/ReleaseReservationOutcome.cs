namespace Inventory.Application;

public enum ReleaseReservationOutcome
{
    // Units returned to available stock, reservation Released.
    Released,

    // No reservation, or it is already Released - order.cancelled is
    // published on every cancellation, including OutOfStock (docs/07).
    NothingToRelease,

    // This eventId was already applied (NFR-ARC-04).
    Duplicate,
}
