using System.Text.Json;
using System.Text.RegularExpressions;

namespace BuildingBlocks.Messaging;

// Reads only the routing fields of the envelope (docs/06 "Конверт"): eventType
// to pick a handler, eventId for that handler to dedupe on. `data` is left to
// the handler. Anything that is not an envelope throws (JsonException,
// KeyNotFoundException, InvalidOperationException, FormatException) - the
// consumer treats that as a processing failure, so a poison payload ends in
// the DLQ instead of being silently committed.
public static partial class EventEnvelope
{
    public static string ReadEventType(string payload)
    {
        using var document = JsonDocument.Parse(payload);
        var eventType = document.RootElement.GetProperty("eventType").GetString()
            ?? throw new JsonException("Envelope eventType is null.");

        // docs/06 naming rule (<aggregate>.<past-tense action>, lower case).
        // eventType comes from the message and is echoed into a span tag and
        // a log line, so anything outside the rule - oversized, line breaks -
        // is rejected here rather than written to telemetry (security review,
        // phase 6). The value itself is deliberately not put in the message.
        return eventType.Length <= MaxEventTypeLength && EventTypePattern().IsMatch(eventType)
            ? eventType
            : throw new JsonException("Envelope eventType does not match the event naming rule.");
    }

    public static Guid ReadEventId(string payload)
    {
        using var document = JsonDocument.Parse(payload);
        return document.RootElement.GetProperty("eventId").GetGuid();
    }

    private const int MaxEventTypeLength = 100;

    // \z, not $: in .NET $ also matches just before a trailing "\n", which
    // would let "order.created\n" through.
    [GeneratedRegex(@"^[a-z][a-z0-9_-]*[.][a-z][a-z0-9_.-]*\z")]
    private static partial Regex EventTypePattern();
}
