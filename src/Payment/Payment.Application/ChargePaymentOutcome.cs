namespace Payment.Application;

public enum ChargePaymentOutcome
{
    // payment.succeeded queued.
    Succeeded,

    // payment.failed queued (declined, or the provider kept failing).
    Failed,

    // This eventId was already applied - nothing changed (NFR-ARC-04).
    Duplicate,

    // A different event for an order that already has a payment - the
    // provider is not called again, nothing is published again.
    AlreadyCharged,
}
