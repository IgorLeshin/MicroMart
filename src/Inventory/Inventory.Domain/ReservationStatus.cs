namespace Inventory.Domain;

// inventory.openapi.yaml Reservation.status. There is no "Consumed": a
// Paid/Completed order's reservation stays Reserved (delivery is not
// modeled, FR-ORD-05).
public enum ReservationStatus
{
    Reserved,
    Released,
}
