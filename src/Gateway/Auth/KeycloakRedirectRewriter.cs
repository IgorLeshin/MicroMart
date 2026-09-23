namespace Gateway.Auth;

// The OIDC handler discovers metadata and exchanges tokens over the internal
// Compose network (http://keycloak:8080 - only containers can resolve that
// hostname), but the browser needs to navigate to wherever Keycloak is
// actually published on the host. Both addresses serve the same realm; only
// the host:port differs, so every endpoint in a discovered URL (the
// authorization endpoint, the end-session endpoint, ...) gets the same
// prefix swap.
public static class KeycloakRedirectRewriter
{
    public static string ToPublicUrl(string issuerAddress, string internalBaseUrl, string publicBaseUrl)
    {
        if (!issuerAddress.StartsWith(internalBaseUrl, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Expected '{issuerAddress}' to start with the internal Keycloak base URL '{internalBaseUrl}'.");
        }

        return publicBaseUrl + issuerAddress[internalBaseUrl.Length..];
    }
}
