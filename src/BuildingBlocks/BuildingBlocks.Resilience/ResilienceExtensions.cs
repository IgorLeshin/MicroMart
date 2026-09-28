using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Polly;
using Polly.CircuitBreaker;

namespace BuildingBlocks.Resilience;

public static class ResilienceExtensions
{
    // docs/04, phase 4 Polly section: one set of parameters for every
    // outgoing HTTP call between MicroMart services (Basket->Catalog,
    // Order->Basket, Order->Catalog) - 5s per-attempt timeout, up to 3
    // retries with exponential backoff+jitter, circuit breaker opens at
    // >=50% failures over a rolling window of >=10 calls in 10s, half-open
    // after 30s. Degradation on failure/open circuit is decided per call by
    // the caller (see BasketMappingExtensions/CreateOrderHandler), not here.
    public static IHttpClientBuilder AddMicroMartResilienceHandler(this IHttpClientBuilder builder, string dependencyName)
    {
        var circuitBreakerStateProvider = new CircuitBreakerStateProvider();

        builder.AddStandardResilienceHandler(options =>
        {
            options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
            options.Retry.MaxRetryAttempts = 3;
            options.Retry.BackoffType = DelayBackoffType.Exponential;
            options.Retry.UseJitter = true;
            options.CircuitBreaker.FailureRatio = 0.5;
            options.CircuitBreaker.MinimumThroughput = 10;
            options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(10);
            options.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(30);
            options.CircuitBreaker.StateProvider = circuitBreakerStateProvider;
            // Not a parameter docs/04 specifies - the standard pipeline's
            // overall timeout has to cover the worst case of attempt timeout
            // * (1 + retries) plus backoff delays between them, or it cuts
            // retries short before the circuit breaker ever sees them. Sized
            // generously above that worst case instead of the 30s default.
            options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(45);
        });

        builder.Services.AddHealthChecks().Add(new HealthCheckRegistration(
            name: $"{dependencyName}-circuit-breaker",
            instance: new CircuitBreakerHealthCheck(circuitBreakerStateProvider, dependencyName),
            failureStatus: HealthStatus.Degraded,
            tags: ["ready"]));

        return builder;
    }
}
