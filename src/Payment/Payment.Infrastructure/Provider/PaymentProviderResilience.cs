using Polly;
using Polly.Retry;
using Polly.Timeout;

namespace Payment.Infrastructure.Provider;

// docs/04 Polly parameters for outgoing calls: 5 s per attempt, up to 3
// retries, exponential backoff with jitter. The base delay is the standard
// resilience handler's default (2 s) that the HTTP calls of phase 4 use too.
// Worst case (every attempt times out): 4 x 5 s + ~2+4+8 s = ~35 s.
public sealed record PaymentProviderResilienceOptions(TimeSpan AttemptTimeout, int MaxRetryAttempts, TimeSpan RetryBaseDelay)
{
    public static PaymentProviderResilienceOptions Default { get; } = new(TimeSpan.FromSeconds(5), 3, TimeSpan.FromSeconds(2));
}

public static class PaymentProviderResilience
{
    public const string PipelineName = "payment-provider";

    // Retry outside, timeout inside: the timeout bounds one attempt, and a
    // timed-out attempt is retried like a transient error. A decline is a
    // result, not an exception, so it is never retried. No circuit breaker
    // (docs/07): messages are processed one at a time, and an open circuit
    // would turn every following charge into an instant payment.failed.
    public static ResiliencePipelineBuilder Configure(ResiliencePipelineBuilder builder, PaymentProviderResilienceOptions options) =>
        builder
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder()
                    .Handle<TimeoutRejectedException>()
                    .Handle<PaymentProviderUnavailableException>(),
                MaxRetryAttempts = options.MaxRetryAttempts,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = options.RetryBaseDelay,
            })
            .AddTimeout(options.AttemptTimeout);
}
