using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace BuildingBlocks.Messaging;

// docs/04 "OpenTelemetry": Confluent.Kafka has no OTel instrumentation of
// its own, so the "<topic> publish" / "<topic> process" spans (NFR-OBS-02)
// are created by hand from this one ActivitySource, and the DLQ counter
// (docs/06 "The DLQ is monitored") lives on this one Meter. A service opts in by
// passing both names to AddMicroMartObservability (tracing.AddSource and
// meterNames) - nothing is exported otherwise. Until phase 6 each service
// had its own names (Order.Infrastructure.Kafka, MicroMart.Inventory.Kafka);
// the span and counter names themselves did not change.
public static class MessagingTelemetry
{
    public const string ActivitySourceName = "MicroMart.Messaging.Kafka";
    public const string MeterName = "MicroMart.Messaging";

    internal static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    private static readonly Meter Meter = new(MeterName);

    public static readonly Counter<long> DeadLettered = Meter.CreateCounter<long>(
        "micromart.kafka.dead_lettered",
        unit: "{message}",
        description: "Messages moved to a dead-letter topic after exhausting retries.");
}
