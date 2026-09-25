using System.Net;
using System.Text;
using System.Text.Json;
using Gateway.Auth;
using Shouldly;

namespace Gateway.Tests.Auth;

public sealed class KeycloakTokenRefresherTests
{
    [Fact]
    public async Task RefreshAsync_OnSuccess_ReturnsNewTokens()
    {
        using var client = new HttpClient(new FakeHandler(_ => Task.FromResult(JsonResponse(HttpStatusCode.OK, new
        {
            access_token = "new-access",
            refresh_token = "new-refresh",
            id_token = "new-id",
            expires_in = 300,
        }))));

        var result = await KeycloakTokenRefresher.RefreshAsync(
            client, "http://keycloak.test/token", "gateway-bff", "secret", "old-refresh", "localhost:8081", CancellationToken.None);

        result.Success.ShouldBeTrue();
        result.AccessToken.ShouldBe("new-access");
        result.RefreshToken.ShouldBe("new-refresh");
        result.IdToken.ShouldBe("new-id");
        result.ExpiresAt.ShouldNotBeNull();
        result.ExpiresAt!.Value.ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddSeconds(295));
    }

    [Fact]
    public async Task RefreshAsync_SendsTheRefreshTokenGrant()
    {
        string? sentBody = null;
        Uri? sentUri = null;
        string? sentHost = null;
        var handler = new FakeHandler(async request =>
        {
            sentUri = request.RequestUri;
            sentHost = request.Headers.Host;
            sentBody = await request.Content!.ReadAsStringAsync();
            return JsonResponse(HttpStatusCode.OK, new { access_token = "a", expires_in = 60 });
        });
        using var client = new HttpClient(handler);

        await KeycloakTokenRefresher.RefreshAsync(
            client, "http://keycloak.test/token", "gateway-bff", "secret", "old-refresh", "localhost:8081", CancellationToken.None);

        sentUri.ShouldBe(new Uri("http://keycloak.test/token"));
        sentBody.ShouldNotBeNull();
        sentBody.ShouldContain("grant_type=refresh_token");
        sentBody.ShouldContain("refresh_token=old-refresh");
        sentBody.ShouldContain("client_id=gateway-bff");
        sentBody.ShouldContain("client_secret=secret");
    }

    [Fact]
    public async Task RefreshAsync_OverridesTheHostHeaderToThePublicIssuer()
    {
        // Regression test for a real bug caught only by a live run against
        // Keycloak (Phase 2 closing review, PR-0037): calling the token
        // endpoint over the internal network with its own Host header made
        // Keycloak reject a perfectly valid refresh token as
        // "Invalid token issuer", because the token is bound to the public
        // host the original browser login used, not the internal one this
        // call's RequestUri actually connects to.
        string? sentHost = null;
        var handler = new FakeHandler(request =>
        {
            sentHost = request.Headers.Host;
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, new { access_token = "a", expires_in = 60 }));
        });
        using var client = new HttpClient(handler);

        await KeycloakTokenRefresher.RefreshAsync(
            client, "http://keycloak-internal.test/token", "gateway-bff", "secret", "old-refresh", "localhost:8081", CancellationToken.None);

        sentHost.ShouldBe("localhost:8081");
    }

    [Fact]
    public async Task RefreshAsync_OnNonSuccessStatus_ReturnsFailure()
    {
        using var client = new HttpClient(new FakeHandler(_ =>
            Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, new { error = "invalid_grant" }))));

        var result = await KeycloakTokenRefresher.RefreshAsync(
            client, "http://keycloak.test/token", "gateway-bff", "secret", "dead-refresh", "localhost:8081", CancellationToken.None);

        result.Success.ShouldBeFalse();
        result.AccessToken.ShouldBeNull();
    }

    [Fact]
    public async Task RefreshAsync_OnNetworkFailure_ReturnsFailure()
    {
        using var client = new HttpClient(new FakeHandler(_ => throw new HttpRequestException("connection refused")));

        var result = await KeycloakTokenRefresher.RefreshAsync(
            client, "http://keycloak.test/token", "gateway-bff", "secret", "dead-refresh", "localhost:8081", CancellationToken.None);

        result.Success.ShouldBeFalse();
    }

    [Fact]
    public async Task RefreshAsync_OnClientTimeout_ReturnsFailureInsteadOfThrowing()
    {
        // Regression test (code-reviewer, PR-0037): a client-side Timeout
        // throws TaskCanceledException, a different type than
        // HttpRequestException - originally uncaught, so this call would
        // propagate an unhandled exception instead of failing closed like
        // every other error path.
        using var client = new HttpClient(new FakeHandler(async (request, cancellationToken) =>
        {
            // Must observe the real, per-call token: HttpClient.Timeout
            // cancels it, it doesn't abort the pipeline out from under a
            // handler that ignores cancellation entirely.
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
            return JsonResponse(HttpStatusCode.OK, new { access_token = "a", expires_in = 60 });
        }))
        {
            Timeout = TimeSpan.FromMilliseconds(50),
        };

        var result = await KeycloakTokenRefresher.RefreshAsync(
            client, "http://keycloak.test/token", "gateway-bff", "secret", "old-refresh", "localhost:8081", CancellationToken.None);

        result.Success.ShouldBeFalse();
    }

    [Fact]
    public async Task RefreshAsync_WhenCallerCancels_StillPropagatesTheCancellation()
    {
        // The timeout regression fix above must not also swallow a real
        // caller-driven cancellation (e.g. the browser disconnecting
        // mid-request) - only the HttpClient's own internal Timeout should
        // be treated as an ordinary refresh failure.
        using var cts = new CancellationTokenSource();
        using var client = new HttpClient(new FakeHandler(async request =>
        {
            await cts.CancelAsync();
            cts.Token.ThrowIfCancellationRequested();
            return JsonResponse(HttpStatusCode.OK, new { access_token = "a", expires_in = 60 });
        }));

        await Should.ThrowAsync<OperationCanceledException>(() => KeycloakTokenRefresher.RefreshAsync(
            client, "http://keycloak.test/token", "gateway-bff", "secret", "old-refresh", "localhost:8081", cts.Token));
    }

    [Fact]
    public async Task RefreshAsync_OnMalformedJsonResponse_ReturnsFailureInsteadOfThrowing()
    {
        // Regression test (security-reviewer, PR-0037): a 200 with a body
        // that isn't the expected JSON shape (e.g. an HTML error page from a
        // misconfigured proxy) must fail closed, not throw JsonException
        // through OnValidatePrincipal.
        using var client = new HttpClient(new FakeHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<html>not json</html>", Encoding.UTF8, "text/html"),
        })));

        var result = await KeycloakTokenRefresher.RefreshAsync(
            client, "http://keycloak.test/token", "gateway-bff", "secret", "old-refresh", "localhost:8081", CancellationToken.None);

        result.Success.ShouldBeFalse();
    }

    [Fact]
    public async Task RefreshAsync_OnMissingAccessTokenInResponse_ReturnsFailure()
    {
        using var client = new HttpClient(new FakeHandler(_ =>
            Task.FromResult(JsonResponse(HttpStatusCode.OK, new { expires_in = 60 }))));

        var result = await KeycloakTokenRefresher.RefreshAsync(
            client, "http://keycloak.test/token", "gateway-bff", "secret", "old-refresh", "localhost:8081", CancellationToken.None);

        result.Success.ShouldBeFalse();
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, object body) => new(statusCode)
    {
        Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
    };

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        // Overload without a cancellationToken parameter, for the (common)
        // case where a test doesn't care about it - only
        // RefreshAsync_OnClientTimeout needs the real one, to prove the
        // delay actually observes HttpClient.Timeout's cancellation instead
        // of ignoring it and completing anyway.
        public FakeHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond)
            : this((request, _) => respond(request))
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(request, cancellationToken);
    }
}
