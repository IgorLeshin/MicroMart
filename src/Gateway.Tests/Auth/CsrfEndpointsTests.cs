using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using global::Gateway.Auth;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Gateway.Tests.Auth;

public sealed class CsrfEndpointsTests(GatewayTestFactory factory) : IClassFixture<GatewayTestFactory>
{
    [Fact]
    public async Task GetCsrf_ReturnsATokenAndSetsTheAntiforgeryCookie()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/bff/csrf");
        var body = await response.Content.ReadFromJsonAsync<CsrfTokenResponse>();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldNotBeNull();
        body.Token.ShouldNotBeNullOrEmpty();
        response.Headers.TryGetValues("Set-Cookie", out var cookies).ShouldBeTrue();
        cookies!.ShouldContain(c => c.StartsWith("mm.csrf=", StringComparison.Ordinal));
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task Post_ToApiV1_WithoutCsrfToken_ReturnsForbidden()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsync("/api/v1/products", content: null);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        body.GetProperty("code").GetString().ShouldBe("gateway.csrf.invalid");
        // Regression guard: WriteAsJsonAsync's overload without an explicit
        // contentType argument silently ignores a Response.ContentType set
        // beforehand and writes "application/json" instead - a real,
        // previously-uncaught bug found while adding the rate limiter's own
        // ProblemDetails response (same pattern, same file).
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [Fact]
    public async Task Get_ToApiV1_WithoutCsrfToken_IsNotBlockedByCsrf()
    {
        // Proves the middleware only gates mutating methods: with no CSRF
        // token at all, a GET must not come back 403 from our own check (it
        // may still fail downstream - GatewayTestFactory has no real catalog
        // destination - but that is not what this test is about).
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/products");

        response.StatusCode.ShouldNotBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Post_ToApiV1_WithValidCookieButMismatchedHeader_ReturnsForbidden()
    {
        // The realistic attack shape: an attacker's cross-site page can make
        // the browser send the mm.csrf cookie along automatically, but can't
        // read its value to produce a matching X-CSRF-TOKEN header - a
        // present-but-wrong header must still be rejected, not just a
        // missing one (covered by Post_ToApiV1_WithoutCsrfToken_ReturnsForbidden).
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await client.GetAsync("/bff/csrf");

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/products");
        request.Headers.Add("X-CSRF-TOKEN", "not-the-real-token");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        body.GetProperty("code").GetString().ShouldBe("gateway.csrf.invalid");
    }

    [Fact]
    public async Task Post_ToApiV1_WithMatchingCsrfCookieAndHeader_PassesCsrfCheck()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

        var csrfResponse = await client.GetAsync("/bff/csrf");
        var token = (await csrfResponse.Content.ReadFromJsonAsync<CsrfTokenResponse>())!.Token;

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/products");
        request.Headers.Add("X-CSRF-TOKEN", token);

        var response = await client.SendAsync(request);

        // Not the CSRF middleware's own rejection - whatever else happens
        // downstream (GatewayTestFactory has no real catalog destination) is
        // out of scope for this test.
        response.StatusCode.ShouldNotBe(HttpStatusCode.Forbidden);
    }
}
