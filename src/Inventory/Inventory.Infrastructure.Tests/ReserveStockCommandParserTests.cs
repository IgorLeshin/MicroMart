namespace Inventory.Infrastructure.Tests;

public class ReserveStockCommandParserTests
{
    // Shaped like docs/api/events/schemas/reserve-stock.v1.json - only the
    // fields Inventory actually reads matter for this test, the rest of the
    // envelope (producer, correlationId, causationId, occurredAt) is present
    // for realism but ignored by the parser.
    // Internal, not private: EventContractTests reuses this exact
    // fixture to prove it is itself a contract-valid reserve-stock message.
    internal const string Payload = """
        {
          "eventId": "0192f0c8-0000-7000-8000-000000000001",
          "eventType": "reserve-stock",
          "eventVersion": 1,
          "occurredAt": "2026-09-27T10:15:00Z",
          "producer": "order-service",
          "correlationId": "0192f0c8-0000-7000-8000-000000000002",
          "causationId": null,
          "data": {
            "orderId": "0192f0c8-0000-7000-8000-000000000002",
            "items": [
              { "productId": "0192f0c8-0000-7000-8000-000000000004", "quantity": 2 },
              { "productId": "0192f0c8-0000-7000-8000-000000000005", "quantity": 1 }
            ]
          }
        }
        """;

    [Fact]
    public void Parse_WithAValidPayload_ExtractsEventIdOrderIdAndItems()
    {
        var command = ReserveStockCommandParser.Parse(Payload);

        command.EventId.ShouldBe(Guid.Parse("0192f0c8-0000-7000-8000-000000000001"));
        command.OrderId.ShouldBe(Guid.Parse("0192f0c8-0000-7000-8000-000000000002"));
        command.Items.Count.ShouldBe(2);
        command.Items[0].ProductId.ShouldBe(Guid.Parse("0192f0c8-0000-7000-8000-000000000004"));
        command.Items[0].Quantity.ShouldBe(2);
        command.Items[1].ProductId.ShouldBe(Guid.Parse("0192f0c8-0000-7000-8000-000000000005"));
        command.Items[1].Quantity.ShouldBe(1);
    }

    [Fact]
    public void Parse_WithMalformedJson_ThrowsJsonException() =>
        Should.Throw<System.Text.Json.JsonException>(() => ReserveStockCommandParser.Parse("not json"));

    // Security review M1: Guid.Empty (or a missing id, which binds to it) would
    // be stored in processed_messages once and then silently swallow every
    // later message without an id as a "duplicate". Throwing sends it to the
    // DLQ instead, where it is visible.
    [Theory]
    [InlineData("0192f0c8-0000-7000-8000-000000000001", "00000000-0000-0000-0000-000000000000")]
    [InlineData("00000000-0000-0000-0000-000000000000", "0192f0c8-0000-7000-8000-000000000002")]
    public void Parse_WithAnEmptyEventIdOrOrderId_ThrowsJsonException(string eventId, string orderId)
    {
        var payload = Payload
            .Replace("0192f0c8-0000-7000-8000-000000000001", eventId, StringComparison.Ordinal)
            .Replace("\"orderId\": \"0192f0c8-0000-7000-8000-000000000002\"", "\"orderId\": \"" + orderId + "\"", StringComparison.Ordinal);

        Should.Throw<System.Text.Json.JsonException>(() => ReserveStockCommandParser.Parse(payload));
    }
}
