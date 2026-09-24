using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Gateway.Tests;

// A fresh GatewayTestFactory per test, not IClassFixture: the global rate
// limiter's state (permits consumed in the current window) lives for the
// whole factory/host lifetime, so sharing one factory across these test
// methods would make the outcome depend on run order - each test needs its
// own untouched budget.
public sealed class RateLimitingTests
{
    [Fact]
    public async Task Requests_WithinLimit_AllSucceed()
    {
        using var factory = new GatewayTestFactory();
        using var client = factory.CreateClient();

        for (var i = 0; i < GatewayRateLimits.PermitLimit; i++)
        {
            var response = await client.GetAsync("/bff/user");
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Requests_ExceedingLimit_ReturnsProblemDetailsWithCode()
    {
        using var factory = new GatewayTestFactory();
        using var client = factory.CreateClient();

        for (var i = 0; i < GatewayRateLimits.PermitLimit; i++)
        {
            await client.GetAsync("/bff/user");
        }

        var response = await client.GetAsync("/bff/user");

        ((int)response.StatusCode).ShouldBe(429);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("code").GetString().ShouldBe("gateway.rate_limit.exceeded");
    }

    // Docker's own HEALTHCHECK (Dockerfile) polls /health/ready specifically
    // - must never be throttled by real traffic sharing its budget. This
    // proves the exclusion for the exact path the Dockerfile uses, not just
    // that the /health prefix match works in general.
    [Fact]
    public async Task HealthReadyEndpoint_IsNeverRateLimited()
    {
        using var factory = new GatewayTestFactory();
        using var client = factory.CreateClient();

        for (var i = 0; i < GatewayRateLimits.PermitLimit + 5; i++)
        {
            var response = await client.GetAsync("/health/ready");
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }
}
