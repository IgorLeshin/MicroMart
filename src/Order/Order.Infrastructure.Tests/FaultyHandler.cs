namespace Order.Infrastructure.Tests;

// Fails every request instantly - stands in for Basket/Catalog being fully
// down, so the Http*ClientTests don't need a real socket-level timeout.
internal sealed class FaultyHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromException<HttpResponseMessage>(new HttpRequestException("Simulated dependency outage."));
}
