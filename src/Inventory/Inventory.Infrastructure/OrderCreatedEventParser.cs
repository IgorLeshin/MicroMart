using System.Text.Json;
using Inventory.Application;
using Inventory.Domain;

namespace Inventory.Infrastructure;

// Parses the order.created envelope (docs/api/events/schemas/order.created.v1.json)
// into what ReserveStockHandler needs - only eventId/orderId/items, the rest
// of the envelope (producer, correlationId, occurredAt...) is not needed by
// Inventory. Pure/no I/O so it is unit-testable without a broker.
// Public, not internal: unit-tested directly (no InternalsVisibleTo in this
// codebase).
public static class OrderCreatedEventParser
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ReserveStockCommand Parse(string json)
    {
        var envelope = JsonSerializer.Deserialize<OrderCreatedEnvelope>(json, JsonOptions)
            ?? throw new JsonException("order.created payload deserialized to null.");
        var data = envelope.Data ?? throw new JsonException("order.created has no data.");
        RequiredIds.Ensure(envelope.EventId, data.OrderId);

        var items = (data.Items ?? throw new JsonException("order.created has no data.items."))
            .Select(i => new ReservationItem(i.ProductId, i.Quantity))
            .ToList();

        return new ReserveStockCommand(envelope.EventId, data.OrderId, items);
    }

    private sealed record OrderCreatedEnvelope(Guid EventId, OrderCreatedDataDto? Data);

    private sealed record OrderCreatedDataDto(Guid OrderId, IReadOnlyList<OrderCreatedItemDto>? Items);

    private sealed record OrderCreatedItemDto(Guid ProductId, int Quantity);
}
