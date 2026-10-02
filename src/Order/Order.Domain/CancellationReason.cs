namespace Order.Domain;

// order.openapi.yaml CancellationReason, and order.cancelled data.reason.
public enum CancellationReason
{
    // reservation.rejected (FR-INV-03).
    OutOfStock,

    // payment.failed (FR-PAY-01).
    PaymentFailed,

    // Saga deadline (FR-ORD-07).
    Timeout,

    // cancelOrder (FR-ORD-06).
    CustomerRequest,
}
