namespace Order.Domain;

// Full lifecycle is Created -> Confirmed -> Paid -> Completed, with Cancelled
// possible before Completed (FR-ORD-02). Only Created is reachable before
// phase 6 - nothing yet transitions a CustomerOrder to any other status.
public enum OrderStatus
{
    Created,
    Confirmed,
    Paid,
    Completed,
    Cancelled,
}
