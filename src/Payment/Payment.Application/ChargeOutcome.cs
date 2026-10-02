namespace Payment.Application;

// What the provider said about a charge, after Polly's retries (docs/07,
// Payment). Everything but Approved becomes a Failed payment.
public enum ChargeOutcome
{
    Approved,

    // A final "no" - not retried.
    Declined,

    // Every attempt timed out.
    ProviderTimeout,

    // Every attempt failed with a transient error.
    ProviderError,
}
