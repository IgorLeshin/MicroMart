namespace Basket.Infrastructure.Tests;

// Fails every request instantly - stands in for Catalog being fully down, so
// HttpCatalogClientTests doesn't need a real socket-level timeout.
internal sealed class FaultyHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromException<HttpResponseMessage>(new HttpRequestException("Simulated Catalog outage."));
}
