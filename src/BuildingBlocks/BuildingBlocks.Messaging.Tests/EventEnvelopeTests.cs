using System.Text.Json;

namespace BuildingBlocks.Messaging.Tests;

public sealed class EventEnvelopeTests
{
    private const string Payload =
        """{"eventId":"0192f0c8-0000-7000-8000-000000000001","eventType":"order.cancelled","data":{"reason":"Timeout"}}""";

    [Fact]
    public void ReadEventType_ReturnsTheEnvelopeEventType()
    {
        EventEnvelope.ReadEventType(Payload).ShouldBe("order.cancelled");
    }

    [Fact]
    public void ReadEventId_ReturnsTheEnvelopeEventId()
    {
        EventEnvelope.ReadEventId(Payload).ShouldBe(Guid.Parse("0192f0c8-0000-7000-8000-000000000001"));
    }

    [Fact]
    public void ReadEventType_WithoutEventType_Throws()
    {
        Should.Throw<KeyNotFoundException>(() => EventEnvelope.ReadEventType("""{"eventId":"0192f0c8-0000-7000-8000-000000000001"}"""));
    }

    [Fact]
    public void ReadEventType_WithNonJson_Throws()
    {
        Should.Throw<JsonException>(() => EventEnvelope.ReadEventType("not json"), customMessage: null);
    }
}

// Security review (phase 6, step 3): eventType comes from the message and
// ends up in a span tag and a log line - an oversized value or one with line
// breaks is not an envelope we produce, so it is rejected (retry -> DLQ)
// instead of being echoed into telemetry.
public sealed class EventEnvelopeEventTypeValidationTests
{
    [Theory]
    [InlineData("Order.Created")]
    [InlineData("order.created\r\nforged log line")]
    [InlineData("order.created\n")]
    [InlineData("ordercreated")]
    [InlineData("")]
    [InlineData("Reserve-Stock")]
    [InlineData("reserve-stock\n")]
    [InlineData("reserve-")]
    [InlineData("-stock")]
    [InlineData("reserve--stock")]
    public void ReadEventType_WithAnEventTypeOutsideTheNamingRule_Throws(string eventType)
    {
        var payload = $$$"""{"eventId":"0192f0c8-0000-7000-8000-000000000001","eventType":{{{System.Text.Json.JsonSerializer.Serialize(eventType)}}}}""";

        Should.Throw<System.Text.Json.JsonException>(() => EventEnvelope.ReadEventType(payload));
    }

    [Fact]
    public void ReadEventType_WithAnOversizedEventType_Throws()
    {
        var payload = $$$"""{"eventType":"{{{new string('a', 101)}}}"}""";

        Should.Throw<System.Text.Json.JsonException>(() => EventEnvelope.ReadEventType(payload));
    }

    [Theory]
    [InlineData("order.created")]
    [InlineData("reservation.rejected")]
    [InlineData("payment.succeeded")]
    [InlineData("reservation.released")]
    [InlineData("payment.refunded")]
    // Saga commands (docs/06 "Commands (Kafka)", ADR-0022) share the envelope
    // and the eventType field. Found live in step 11: the event-only rule
    // sent every command to the DLQ; handler unit tests bypass this check.
    [InlineData("reserve-stock")]
    [InlineData("release-reservation")]
    [InlineData("charge-payment")]
    [InlineData("refund-payment")]
    public void ReadEventType_WithEveryEventTypeWePublish_IsAccepted(string eventType)
    {
        EventEnvelope.ReadEventType($$$"""{"eventType":"{{{eventType}}}"}""").ShouldBe(eventType);
    }
}
