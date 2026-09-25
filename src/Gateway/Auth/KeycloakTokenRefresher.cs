using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gateway.Auth;

public sealed record TokenRefreshResult(
    bool Success,
    string? AccessToken,
    string? RefreshToken,
    string? IdToken,
    DateTimeOffset? ExpiresAt)
{
    public static readonly TokenRefreshResult Failure = new(false, null, null, null, null);
}

// Server-to-server refresh_token grant against Keycloak's token endpoint -
// the same backchannel path the original code-for-token exchange already
// uses (PR-0023), just re-entered on a schedule instead of once at login.
public static class KeycloakTokenRefresher
{
    public static async Task<TokenRefreshResult> RefreshAsync(
        HttpClient httpClient,
        string tokenEndpoint,
        string clientId,
        string clientSecret,
        string refreshToken,
        string publicHost,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, tokenEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
            }),
            // The refresh token is bound to the *public* issuer
            // (Keycloak stamps a login's tokens with whatever host the
            // browser actually used, PR-0023) - calling the token endpoint
            // over the internal Compose network with its own Host header
            // makes Keycloak see this request as arriving via a different
            // issuer than the one the token was minted for, and it rejects
            // the grant ("Invalid token issuer") despite the token itself
            // being perfectly valid. Overriding just the Host header (not
            // RequestUri, which still points at the real internal address)
            // makes Keycloak perceive the request the same way it would a
            // real browser-originated refresh - confirmed live against a
            // real Keycloak instance during the Phase 2 closing review
            // (PR-0037); the original code-for-token exchange in PR-0023
            // never needed this because an authorization code isn't a JWT
            // carrying its own iss claim the way a refresh token is.
            Headers = { Host = publicHost },
        };

        try
        {
            var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return TokenRefreshResult.Failure;
            }

            var payload = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken: cancellationToken);
            if (payload?.AccessToken is null)
            {
                return TokenRefreshResult.Failure;
            }

            var expiresAt = DateTimeOffset.UtcNow.AddSeconds(payload.ExpiresIn);
            return new TokenRefreshResult(true, payload.AccessToken, payload.RefreshToken, payload.IdToken, expiresAt);
        }
        catch (HttpRequestException)
        {
            // Keycloak unreachable, or the refresh_token itself is dead
            // (expired/revoked) - either way, the caller treats this the
            // same: stop trusting the session, don't keep retrying silently.
            // code-reviewer/security-reviewer (PR-0037): this also covers a
            // genuinely transient outage (e.g. Keycloak mid-restart), which
            // means a brief blip can sign a session out rather than retry on
            // the next request - a deliberate fail-closed choice for this
            // project, not an oversight.
            return TokenRefreshResult.Failure;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The HttpClient's own configured Timeout fired (Keycloak
            // reachable but not responding in time) - a different exception
            // type than HttpRequestException, easy to miss (code-reviewer,
            // PR-0037: this was originally uncaught and became an unhandled
            // 500 for every session mid-refresh). The `when` guard means a
            // real caller-driven cancellation (cancellationToken itself
            // fired) still propagates instead of being swallowed here.
            return TokenRefreshResult.Failure;
        }
        catch (JsonException)
        {
            // A 200 response with a malformed/unexpected body (security-
            // reviewer, PR-0037) - fail closed the same as every other
            // error path here, not an unhandled exception.
            return TokenRefreshResult.Failure;
        }
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("id_token")] string? IdToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
