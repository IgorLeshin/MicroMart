namespace Inventory.Application;

public enum ReleaseReservationOutcome
{
    // Units returned to available stock, reservation Released.
    Released,

    // No reservation, or it is already Released - the orchestrator sends
    // release-reservation while the reservation's fate is still unknown
    // (docs/07 races), so this is a normal answer.
    NothingToRelease,

    // This eventId was already applied (NFR-ARC-04).
    Duplicate,
}
