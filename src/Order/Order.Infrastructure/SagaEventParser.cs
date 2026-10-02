using System.Text.Json;

namespace Order.Infrastructure;

// The only fields Order needs from a saga event about one of its orders
// (reservation.*, later payment.*): the eventId to dedupe on and
// data.orderId. A missing or empty id throws - the consumer treats that as a
// poison message (retries, then the DLQ) instead of storing Guid.Empty in
// processed_messages, where it would swallow every later id-less message
// (same rule as Inventory, security review of phase 6 step 4).
// Public: unit-tested directly (no InternalsVisibleTo in this codebase).
public static class SagaEventParser
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static (Guid EventId, Guid OrderId) ReadIds(string json)
    {
        var envelope = JsonSerializer.Deserialize<Envelope>(json, JsonOptions)
            ?? throw new JsonException("Saga event payload deserialized to null.");
        var data = envelope.Data ?? throw new JsonException("Saga event has no data.");

        if (envelope.EventId == Guid.Empty)
        {
            throw new JsonException("Envelope eventId is missing or empty.");
        }

        if (data.OrderId == Guid.Empty)
        {
            throw new JsonException("data.orderId is missing or empty.");
        }

        return (envelope.EventId, data.OrderId);
    }

    private sealed record Envelope(Guid EventId, OrderRef? Data);

    private sealed record OrderRef(Guid OrderId);
}
