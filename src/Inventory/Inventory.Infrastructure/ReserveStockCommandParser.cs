using System.Text.Json;
using Inventory.Application;
using Inventory.Domain;

namespace Inventory.Infrastructure;

// Parses the reserve-stock envelope (docs/api/events/schemas/reserve-stock.v1.json)
// into what ReserveStockHandler needs - only eventId/orderId/items, the rest
// of the envelope (producer, correlationId, occurredAt...) is not needed by
// Inventory. Pure/no I/O so it is unit-testable without a broker.
// Public, not internal: unit-tested directly (no InternalsVisibleTo in this
// codebase).
public static class ReserveStockCommandParser
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ReserveStockCommand Parse(string json)
    {
        var envelope = JsonSerializer.Deserialize<ReserveStockEnvelope>(json, JsonOptions)
            ?? throw new JsonException("reserve-stock payload deserialized to null.");
        var data = envelope.Data ?? throw new JsonException("reserve-stock has no data.");
        RequiredIds.Ensure(envelope.EventId, data.OrderId);

        var items = (data.Items ?? throw new JsonException("reserve-stock has no data.items."))
            .Select(i => new ReservationItem(i.ProductId, i.Quantity))
            .ToList();

        return new ReserveStockCommand(envelope.EventId, data.OrderId, items);
    }

    private sealed record ReserveStockEnvelope(Guid EventId, ReserveStockDataDto? Data);

    private sealed record ReserveStockDataDto(Guid OrderId, IReadOnlyList<ReserveStockItemDto>? Items);

    private sealed record ReserveStockItemDto(Guid ProductId, int Quantity);
}
