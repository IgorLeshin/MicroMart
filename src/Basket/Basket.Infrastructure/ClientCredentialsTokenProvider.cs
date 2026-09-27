using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace Basket.Infrastructure;

// Caches a Client Credentials access token (ADR-0014) in memory, refreshing
// shortly before it expires instead of on every call. Not a generic reusable
// abstraction - Basket only ever authenticates as this one service identity
// today, so a single-client provider is all ADR-0017's "no magic beyond what
// the task needs" calls for.
internal sealed class ClientCredentialsTokenProvider(
    HttpClient httpClient, string tokenEndpoint, string clientId, string clientSecret, TimeProvider timeProvider) : IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _expiresAt = DateTimeOffset.MinValue;

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (_accessToken is not null && timeProvider.GetUtcNow() < _expiresAt)
        {
            return _accessToken;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            // Re-check: another caller may have refreshed it while this one waited.
            if (_accessToken is not null && timeProvider.GetUtcNow() < _expiresAt)
            {
                return _accessToken;
            }

            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
            });
            using var response = await httpClient.PostAsync(tokenEndpoint, form, cancellationToken);
            response.EnsureSuccessStatusCode();
            var token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken: cancellationToken)
                ?? throw new InvalidOperationException("Keycloak's token response body was empty.");

            _accessToken = token.AccessToken;
            // Refresh a bit before actual expiry, not exactly at it.
            _expiresAt = timeProvider.GetUtcNow().AddSeconds(Math.Max(token.ExpiresIn - 30, 0));
            return _accessToken;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
