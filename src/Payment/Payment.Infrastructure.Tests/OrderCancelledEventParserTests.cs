using System.Text.Json;

namespace Payment.Infrastructure.Tests;

public sealed class OrderCancelledEventParserTests
{
    // Internal: EventContractTests proves this fixture is itself a
    // contract-valid order.cancelled message.
    internal const string Payload = """
        {
          "eventId": "0192f0c8-0000-7000-8000-000000000031",
          "eventType": "order.cancelled",
          "eventVersion": 1,
          "occurredAt": "2026-10-02T10:20:00Z",
          "producer": "order-service",
          "correlationId": "0192f0c8-0000-7000-8000-000000000002",
          "causationId": null,
          "data": {
            "orderId": "0192f0c8-0000-7000-8000-000000000002",
            "reason": "CustomerRequest"
          }
        }
        """;

    [Fact]
    public void Parse_WithAValidPayload_ExtractsEventIdAndOrderId()
    {
        var command = OrderCancelledEventParser.Parse(Payload);

        command.EventId.ShouldBe(Guid.Parse("0192f0c8-0000-7000-8000-000000000031"));
        command.OrderId.ShouldBe(Guid.Parse("0192f0c8-0000-7000-8000-000000000002"));
    }

    [Fact]
    public void Parse_WithMalformedJson_ThrowsJsonException() =>
        Should.Throw<JsonException>(() => OrderCancelledEventParser.Parse("not json"));

    [Theory]
    [InlineData("0192f0c8-0000-7000-8000-000000000031", "00000000-0000-0000-0000-000000000000")]
    [InlineData("00000000-0000-0000-0000-000000000000", "0192f0c8-0000-7000-8000-000000000002")]
    public void Parse_WithAnEmptyEventIdOrOrderId_ThrowsJsonException(string eventId, string orderId)
    {
        var payload = Payload
            .Replace("0192f0c8-0000-7000-8000-000000000031", eventId, StringComparison.Ordinal)
            .Replace("\"orderId\": \"0192f0c8-0000-7000-8000-000000000002\"", "\"orderId\": \"" + orderId + "\"", StringComparison.Ordinal);

        Should.Throw<JsonException>(() => OrderCancelledEventParser.Parse(payload));
    }

    [Fact]
    public void Parse_WithoutData_ThrowsJsonException() =>
        Should.Throw<JsonException>(() => OrderCancelledEventParser.Parse(
            """{ "eventId": "0192f0c8-0000-7000-8000-000000000031" }"""));
}
