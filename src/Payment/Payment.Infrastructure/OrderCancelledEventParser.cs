using System.Text.Json;
using Payment.Application;

namespace Payment.Infrastructure;

// Parses order.cancelled (docs/api/events/schemas/order.cancelled.v1.json).
// data.reason is not read: a Succeeded payment is refunded whatever the
// reason was (docs/07).
public static class OrderCancelledEventParser
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static RefundPaymentCommand Parse(string json)
    {
        var envelope = JsonSerializer.Deserialize<Envelope>(json, JsonOptions)
            ?? throw new JsonException("order.cancelled payload deserialized to null.");
        var data = envelope.Data ?? throw new JsonException("order.cancelled has no data.");
        RequiredIds.Ensure(envelope.EventId, data.OrderId);

        return new RefundPaymentCommand(envelope.EventId, data.OrderId);
    }

    private sealed record Envelope(Guid EventId, DataDto? Data);

    private sealed record DataDto(Guid OrderId);
}
