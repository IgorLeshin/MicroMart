namespace Payment.Domain;

// payment.failed data.reason (docs/api/events/schemas/payment.failed.v1.json).
public enum PaymentFailureReason
{
    // The provider answered "no" - a final answer, never retried.
    Declined,

    // Every attempt outlasted Polly's per-attempt timeout.
    ProviderTimeout,

    // Every attempt failed with a transient provider error.
    ProviderError,
}
