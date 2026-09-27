using System.Text.Json;
using Inventory.Application;

namespace Inventory.Infrastructure;

// Parses the order.created envelope (docs/api/events/schemas/order.created.v1.json)
// into what ApplyOrderCreatedHandler needs - only eventId/orderId/items, the
// rest of the envelope (producer, correlationId, occurredAt...) is not needed
// by Inventory. Pure/no I/O so it is unit-testable without a broker
// (OrderCreatedConsumerService is the thing that actually needs Kafka).
// Public, not internal: unit-tested directly (OrderCreatedEventParserTests)
// without a broker, same reasoning as Order.Infrastructure.OutboxRelayService
// being public for its own direct unit tests - this codebase has no
// InternalsVisibleTo wiring, so a type that needs a dedicated unit test has
// to be public.
public static class OrderCreatedEventParser
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ApplyOrderCreatedCommand Parse(string json)
    {
        var envelope = JsonSerializer.Deserialize<OrderCreatedEnvelope>(json, JsonOptions)
            ?? throw new JsonException("order.created payload deserialized to null.");

        var items = envelope.Data.Items
            .Select(i => new OrderCreatedItem(i.ProductId, i.Quantity))
            .ToList();

        return new ApplyOrderCreatedCommand(envelope.EventId, envelope.Data.OrderId, items);
    }

    private sealed record OrderCreatedEnvelope(Guid EventId, OrderCreatedDataDto Data);

    private sealed record OrderCreatedDataDto(Guid OrderId, IReadOnlyList<OrderCreatedItemDto> Items);

    private sealed record OrderCreatedItemDto(Guid ProductId, int Quantity);
}
