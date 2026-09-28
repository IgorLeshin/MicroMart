using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace BuildingBlocks.Resilience.Tests;

public sealed class ResilienceExtensionsTests
{
    [Fact]
    public async Task AddMicroMartResilienceHandler_RegistersAHealthyCheck_BeforeAnyCallIsMade()
    {
        var provider = BuildProvider();

        var report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync();

        report.Entries["dependency-circuit-breaker"].Status.ShouldBe(HealthStatus.Healthy);
    }

    [Fact]
    public async Task AddMicroMartResilienceHandler_ReportsDegraded_OnceTheCircuitBreakerOpens()
    {
        var provider = BuildProvider();
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("dependency");

        // docs/04: circuit breaker opens at >=50% failures over >=10 calls in
        // a 10s window - firing enough failing calls in parallel lands all of
        // their first attempts inside that window almost immediately,
        // without waiting on retry backoff delays between them.
        var calls = Enumerable.Range(0, 20).Select(_ => InvokeIgnoringFailureAsync(client));
        await Task.WhenAll(calls);

        var report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync();

        report.Entries["dependency-circuit-breaker"].Status.ShouldBe(HealthStatus.Degraded);
    }

    private static async Task InvokeIgnoringFailureAsync(HttpClient client)
    {
        try
        {
            await client.GetAsync("http://dependency/");
        }
        catch (Exception)
        {
            // Expected - FaultyHandler always fails, this call only exists to
            // feed failures to the circuit breaker.
        }
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient("dependency")
            .ConfigurePrimaryHttpMessageHandler(() => new FaultyHandler())
            .AddMicroMartResilienceHandler("dependency");

        return services.BuildServiceProvider();
    }
}
