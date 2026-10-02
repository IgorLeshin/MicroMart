namespace Payment.Application;

public enum RefundPaymentOutcome
{
    // The provider returned the money; payment is Refunded (FR-PAY-02).
    Refunded,

    // No payment, a Failed one, or already Refunded - order.cancelled is
    // published on every cancellation, most of them before any charge (docs/07).
    NothingToRefund,

    // This eventId was already applied (NFR-ARC-04).
    Duplicate,
}
