using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace BuildingBlocks.Observability;

/// <summary>
/// docs/04 (Observability and resilience, phase 4): one shared OTel setup for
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
        Action<TracerProviderBuilder>? configureTracing = null,
        IReadOnlyCollection<string>? meterNames = null)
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
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation();
                // Opt-in seam for a service's own System.Diagnostics.Metrics
                // meters (e.g. Inventory's dead-letter counter) - same shape
                // as configureTracing above: most services have none, so this
                // stays null rather than forcing every caller to pass [].
                if (meterNames is not null)
                {
                    metrics.AddMeter([.. meterNames]);
                }

                metrics.AddOtlpExporter();
            })
            .WithLogging(logging => logging.AddOtlpExporter());

        return builder;
    }
}
