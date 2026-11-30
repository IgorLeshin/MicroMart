using System.Diagnostics;

namespace BuildingBlocks.Observability;

/// <summary>
/// W3C Trace Context propagation over Kafka message headers (NFR-OBS-02,
/// docs/06 "traceparent (...) is passed in the Kafka message headers").
/// Confluent.Kafka has no OTel instrumentation of its own, unlike ASP.NET
/// Core/HttpClient/Npgsql (see <see cref="ObservabilityExtensions"/>), so a
/// producer and consumer each inject/extract this header by hand. Kept
/// framework-agnostic (no Confluent.Kafka reference here, callers pass a
/// header getter/setter) so it stays genuine shared infrastructure, not
/// coupled to one client library - same "infrastructure only, no domain logic"
/// allowance docs/04 already grants <see cref="ObservabilityExtensions"/>.
/// </summary>
public static class KafkaTraceContext
{
    public const string TraceParentHeaderName = "traceparent";

    // Activity.Id is already formatted as a W3C traceparent string when
    // Activity.DefaultIdFormat is W3C (.NET's default) - no manual formatting
    // needed on the way out.
    public static void Inject(Activity? activity, Action<string, string> setHeader)
    {
        if (activity?.Id is { } traceParent)
        {
            setHeader(TraceParentHeaderName, traceParent);
        }
    }

    // Returns null (not default(ActivityContext)) when there is no/an
    // unparsable header, so a caller can tell "no parent" apart from "a
    // parent with an all-zero trace id" and fall back to
    // ActivitySource.StartActivity's own default-parent behavior (ambient
    // Activity.Current, or a fresh root trace).
    public static ActivityContext? ExtractParentContext(Func<string, string?> getHeader)
    {
        var traceParent = getHeader(TraceParentHeaderName);
        return traceParent is not null && ActivityContext.TryParse(traceParent, traceState: null, out var context)
            ? context
            : null;
    }
}
