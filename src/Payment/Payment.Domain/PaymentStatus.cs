namespace Payment.Domain;

// payment.openapi.yaml Payment.status: Succeeded -> Refunded on
// order.cancelled (FR-PAY-02); Failed is final.
public enum PaymentStatus
{
    Succeeded,
    Failed,
    Refunded,
}
