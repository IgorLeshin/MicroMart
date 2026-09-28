using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace BuildingBlocks.Observability;

/// <summary>
/// docs/04 (Наблюдаемость и устойчивость, фаза 4): one shared OTel setup for
/// every service and the Gateway, not copied per service like
/// <c>HttpCatalogClient</c> was - this is pure infrastructure, not a domain
/// decision. Database tracing is opt-in via <paramref name="configureTracing"/>
/// since not every caller owns a database (Gateway doesn't).
/// </summary>
public static class ObservabilityExtensions
{
    public static WebApplicationBuilder AddMicroMartObservability(
        this WebApplicationBuilder builder,
        string serviceName,
        Action<TracerProviderBuilder>? configureTracing = null)
    {
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing.AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation();
                configureTracing?.Invoke(tracing);
                // Standard OTEL_EXPORTER_OTLP_ENDPOINT env var (set per service in
                // docker-compose.yml) - no MicroMart-specific variable, per docs/04.
                tracing.AddOtlpExporter();
            })
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddOtlpExporter())
            .WithLogging(logging => logging.AddOtlpExporter());

        return builder;
    }
}
