using System.Diagnostics.Metrics;

namespace Inventory.Infrastructure;

// docs/06 "DLQ мониторится": a counter on the standard
// System.Diagnostics.Metrics API, exported by BuildingBlocks.Observability's
// OTel MeterProvider (Inventory.Api opts in via the meterNames parameter of
// AddMicroMartObservability) - visible in Aspire Dashboard's Metrics view
// next to the built-in ASP.NET Core/HttpClient/runtime counters, no separate
// monitoring stack needed for this phase.
public static class KafkaDeadLetterMetrics
{
    public const string MeterName = "MicroMart.Inventory.Kafka";

    private static readonly Meter Meter = new(MeterName);

    public static readonly Counter<long> DeadLettered = Meter.CreateCounter<long>(
        "micromart.kafka.dead_lettered",
        unit: "{message}",
        description: "Messages moved to a dead-letter topic after exhausting retries.");
}
