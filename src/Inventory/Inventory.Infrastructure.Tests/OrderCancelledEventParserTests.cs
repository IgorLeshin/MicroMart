namespace Inventory.Infrastructure.Tests;

public class OrderCancelledEventParserTests
{
    // Internal: EventContractTests proves this fixture is itself a
    // contract-valid order.cancelled message.
    internal const string Payload = """
        {
          "eventId": "0192f0c8-0000-7000-8000-000000000011",
          "eventType": "order.cancelled",
          "eventVersion": 1,
          "occurredAt": "2026-10-02T10:15:00Z",
          "producer": "order-service",
          "correlationId": "0192f0c8-0000-7000-8000-000000000002",
          "causationId": null,
          "data": {
            "orderId": "0192f0c8-0000-7000-8000-000000000002",
            "reason": "Timeout"
          }
        }
        """;

    [Fact]
    public void Parse_WithAValidPayload_ExtractsEventIdAndOrderId()
    {
        var command = OrderCancelledEventParser.Parse(Payload);

        command.EventId.ShouldBe(Guid.Parse("0192f0c8-0000-7000-8000-000000000011"));
        command.OrderId.ShouldBe(Guid.Parse("0192f0c8-0000-7000-8000-000000000002"));
    }

    [Fact]
    public void Parse_WithMalformedJson_ThrowsJsonException() =>
        Should.Throw<System.Text.Json.JsonException>(() => OrderCancelledEventParser.Parse("not json"));

    // Security review M1: Guid.Empty (or a missing id, which binds to it) would
    // be stored in processed_messages once and then silently swallow every
    // later message without an id as a "duplicate". Throwing sends it to the
    // DLQ instead, where it is visible.
    [Theory]
    [InlineData("0192f0c8-0000-7000-8000-000000000011", "00000000-0000-0000-0000-000000000000")]
    [InlineData("00000000-0000-0000-0000-000000000000", "0192f0c8-0000-7000-8000-000000000002")]
    public void Parse_WithAnEmptyEventIdOrOrderId_ThrowsJsonException(string eventId, string orderId)
    {
        var payload = Payload
            .Replace("0192f0c8-0000-7000-8000-000000000011", eventId, StringComparison.Ordinal)
            .Replace("\"orderId\": \"0192f0c8-0000-7000-8000-000000000002\"", "\"orderId\": \"" + orderId + "\"", StringComparison.Ordinal);

        Should.Throw<System.Text.Json.JsonException>(() => OrderCancelledEventParser.Parse(payload));
    }
}
