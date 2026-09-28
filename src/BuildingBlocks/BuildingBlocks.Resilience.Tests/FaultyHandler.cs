namespace BuildingBlocks.Resilience.Tests;

// Fails every request instantly (no real network wait) - stands in for a
// dependency that's fully down, so tests can drive the circuit breaker open
// without waiting on real socket-level timeouts.
internal sealed class FaultyHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromException<HttpResponseMessage>(new HttpRequestException("Simulated dependency failure."));
}
