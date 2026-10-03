namespace Payment.Application;

public enum RefundPaymentOutcome
{
    // The provider returned the money; payment is Refunded (FR-PAY-02).
    Refunded,

    // No payment, a Failed one, or already Refunded - the orchestrator sends
    // refund-payment while the charge may still be in flight (docs/07
    // races), so this is a normal answer.
    NothingToRefund,

    // This eventId was already applied (NFR-ARC-04).
    Duplicate,
}
