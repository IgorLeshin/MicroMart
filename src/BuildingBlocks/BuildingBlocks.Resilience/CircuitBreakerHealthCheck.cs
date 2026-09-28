using Microsoft.Extensions.Diagnostics.HealthChecks;
using Polly.CircuitBreaker;

namespace BuildingBlocks.Resilience;

// docs/04: a service whose circuit breaker to a dependency is open reports
// Degraded, not Unhealthy - it stays in rotation (Basket has a degraded read
// path, Order fails writes closed with a 503) but this makes the open state
// visible in /health/ready and Aspire Dashboard.
internal sealed class CircuitBreakerHealthCheck(CircuitBreakerStateProvider stateProvider, string dependencyName) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var isOpen = stateProvider.CircuitState is CircuitState.Open or CircuitState.Isolated;
        var result = isOpen
            ? HealthCheckResult.Degraded($"Circuit breaker to '{dependencyName}' is open.")
            : HealthCheckResult.Healthy();

        return Task.FromResult(result);
    }
}
