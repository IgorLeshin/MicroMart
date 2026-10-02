namespace Order.Domain;

// Full lifecycle is Created -> Confirmed -> Paid -> Completed, with Cancelled
// possible before Completed (FR-ORD-02). Transitions live in CustomerOrder
// (docs/07-order-saga.md state machine).
public enum OrderStatus
{
    Created,
    Confirmed,
    Paid,
    Completed,
    Cancelled,
}
