namespace Payment.Infrastructure.Provider;

// FR-PAY-01, payment.openapi.yaml FakeProviderSettings.mode.
public enum FakeProviderMode
{
    // Every charge is approved.
    Succeed,

    // Every charge is declined.
    Decline,

    // Every charge attempt hangs past Polly's per-attempt timeout.
    Timeout,

    // Each charge attempt fails transiently with probability FailureRate.
    Random,
}
