using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Gateway.Tests;

// Runs the real ForwardedHeadersMiddleware with the options Program.cs uses,
// against the X-Forwarded-For chains each environment actually produces
// (captured live - see ADR-0021): which address ends up as
// Connection.RemoteIpAddress is exactly what the rate limiter partitions by
// (NFR-SEC-03), so these pin "one bucket per real client, spoofing ignored".
public sealed class ForwardedHeadersTests
{
    [Fact]
    public async Task Compose_SingleTrustedProxy_UsesAddressNginxAppended()
    {
        var options = GatewayForwardedHeaders.Create("172.28.0.254", trustedProxyHops: 1);

        var remote = await ResolveClientAsync(options, peer: "172.28.0.254", forwardedFor: "6.6.6.6, 203.0.113.7");

        remote.ShouldBe(IPAddress.Parse("203.0.113.7"));
    }

    [Fact]
    public async Task Kubernetes_TwoHops_UsesAddressEnvoyAppended()
    {
        var options = GatewayForwardedHeaders.Create("10.244.0.0/16", trustedProxyHops: 2);

        // Client -> Envoy (appends 172.18.0.5, the peer it saw) -> web's
        // nginx (appends Envoy's pod IP) -> Gateway, peer = web's pod IP.
        var remote = await ResolveClientAsync(options, peer: "10.244.0.30", forwardedFor: "6.6.6.6, 172.18.0.5, 10.244.0.22");

        remote.ShouldBe(IPAddress.Parse("172.18.0.5"));
    }

    [Fact]
    public async Task Kubernetes_SingleHop_WouldCollapseEveryClientOntoEnvoy()
    {
        // The regression this configuration exists to prevent: with the
        // default of one hop, every visitor looks like Envoy's pod.
        var options = GatewayForwardedHeaders.Create("10.244.0.0/16", trustedProxyHops: 1);

        var remote = await ResolveClientAsync(options, peer: "10.244.0.30", forwardedFor: "6.6.6.6, 172.18.0.5, 10.244.0.22");

        remote.ShouldBe(IPAddress.Parse("10.244.0.22"));
    }

    [Fact]
    public async Task UntrustedPeer_HeaderIgnored()
    {
        var options = GatewayForwardedHeaders.Create("10.244.0.0/16", trustedProxyHops: 2);

        var remote = await ResolveClientAsync(options, peer: "203.0.113.9", forwardedFor: "6.6.6.6, 10.244.0.22");

        remote.ShouldBe(IPAddress.Parse("203.0.113.9"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_NonPositiveHops_Throws(int hops)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => GatewayForwardedHeaders.Create("10.244.0.0/16", hops));
    }

    private static async Task<IPAddress?> ResolveClientAsync(ForwardedHeadersOptions options, string peer, string forwardedFor)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        context.Request.Headers["X-Forwarded-For"] = forwardedFor;

        var middleware = new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(options));
        await middleware.Invoke(context);

        return context.Connection.RemoteIpAddress;
    }
}
