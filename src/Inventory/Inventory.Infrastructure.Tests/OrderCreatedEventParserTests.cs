namespace Inventory.Infrastructure.Tests;

public class OrderCreatedEventParserTests
{
    // Shaped like docs/api/events/schemas/order.created.v1.json - only the
    // fields Inventory actually reads matter for this test, the rest of the
    // envelope (producer, correlationId, causationId, occurredAt) is present
    // for realism but ignored by the parser.
    // Internal, not private: OrderCreatedContractTests reuses this exact
    // fixture to prove it is itself a contract-valid order.created message.
    internal const string Payload = """
        {
          "eventId": "0192f0c8-0000-7000-8000-000000000001",
          "eventType": "order.created",
          "eventVersion": 1,
          "occurredAt": "2026-09-27T10:15:00Z",
          "producer": "order-service",
          "correlationId": "0192f0c8-0000-7000-8000-000000000002",
          "causationId": null,
          "data": {
            "orderId": "0192f0c8-0000-7000-8000-000000000002",
            "userId": "0192f0c8-0000-7000-8000-000000000003",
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
        var command = OrderCreatedEventParser.Parse(Payload);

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
        Should.Throw<System.Text.Json.JsonException>(() => OrderCreatedEventParser.Parse("not json"));
}
