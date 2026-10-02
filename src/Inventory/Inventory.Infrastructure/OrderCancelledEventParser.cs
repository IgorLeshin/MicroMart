using System.Text.Json;
using Inventory.Application;

namespace Inventory.Infrastructure;

// Parses order.cancelled (docs/api/events/schemas/order.cancelled.v1.json).
// data.reason is not read: Inventory releases a held reservation whatever the
// reason was (docs/07).
public static class OrderCancelledEventParser
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ReleaseReservationCommand Parse(string json)
    {
        var envelope = JsonSerializer.Deserialize<OrderCancelledEnvelope>(json, JsonOptions)
            ?? throw new JsonException("order.cancelled payload deserialized to null.");
        var data = envelope.Data ?? throw new JsonException("order.cancelled has no data.");
        RequiredIds.Ensure(envelope.EventId, data.OrderId);

        return new ReleaseReservationCommand(envelope.EventId, data.OrderId);
    }

    private sealed record OrderCancelledEnvelope(Guid EventId, OrderCancelledDataDto? Data);

    private sealed record OrderCancelledDataDto(Guid OrderId);
}
