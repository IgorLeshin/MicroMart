namespace Inventory.Application;

public enum ReserveStockOutcome
{
    // reservation.created queued.
    Reserved,

    // reservation.rejected queued, nothing reserved (FR-INV-03).
    Rejected,

    // This eventId was already applied - nothing changed (NFR-ARC-04).
    Duplicate,

    // A different event for an order that already holds a reservation -
    // nothing reserved twice, nothing published again.
    AlreadyReserved,
}
