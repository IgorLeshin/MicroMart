using Yarp.ReverseProxy.Forwarder;

namespace Gateway;

// How long YARP may reuse one pooled connection to a downstream service.
// Kubernetes (kube-proxy) balances per TCP connection, not per request: under
// steady traffic a connection never goes idle, so without a lifetime it stays
// on the pod it first reached and replicas added by HPA get no traffic
// (measured live, PR-0076). A finite lifetime makes Gateway open fresh
// connections regularly, which kube-proxy spreads over all ready pods.
public static class GatewayUpstreamConnections
{
    // Validated here, at startup, not on first request: YARP only invokes the
    // returned callback when it builds a cluster's HttpClient.
    public static Action<ForwarderHttpClientContext, SocketsHttpHandler> ConfigureLifetime(int lifetimeSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(lifetimeSeconds, 1);

        var lifetime = TimeSpan.FromSeconds(lifetimeSeconds);
        return (_, handler) => handler.PooledConnectionLifetime = lifetime;
    }
}
