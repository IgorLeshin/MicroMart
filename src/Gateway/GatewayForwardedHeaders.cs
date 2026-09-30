using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Gateway;

// Which address the rate limiter (NFR-SEC-03) sees as the client - see the
// comment above app.UseForwardedHeaders in Program.cs for why each
// environment trusts what it does.
public static class GatewayForwardedHeaders
{
    // trustedProxy: a single IP (KnownProxies) or a CIDR (KnownIPNetworks).
    // trustedProxyHops: how many X-Forwarded-For entries, counted from the
    // right, were appended by our own proxies - compose has one (web's
    // nginx), Kubernetes two (Envoy Gateway, then web's nginx; ADR-0021).
    // Exactly that many, never "all trusted": the entry beyond them is
    // whatever the outermost proxy observed, anything further left is
    // client-supplied and spoofable.
    public static ForwardedHeadersOptions Create(string trustedProxy, int trustedProxyHops)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(trustedProxyHops, 1);

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor,
            ForwardLimit = trustedProxyHops,
        };
        if (trustedProxy.Contains('/'))
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(trustedProxy));
        }
        else
        {
            options.KnownProxies.Add(IPAddress.Parse(trustedProxy));
        }
        return options;
    }
}
