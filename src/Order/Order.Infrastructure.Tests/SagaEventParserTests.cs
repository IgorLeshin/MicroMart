using System.Text.Json;

namespace Order.Infrastructure.Tests;

public class SagaEventParserTests
{
    private const string EmptyId = "00000000-0000-0000-0000-000000000000";

    [Theory]
    [InlineData(SagaFixtures.ReservationCreated, "0192f0c8-0000-7000-8000-000000000021")]
    [InlineData(SagaFixtures.ReservationRejected, "0192f0c8-0000-7000-8000-000000000022")]
    [InlineData(SagaFixtures.PaymentSucceeded, "0192f0c8-0000-7000-8000-000000000041")]
    [InlineData(SagaFixtures.PaymentFailed, "0192f0c8-0000-7000-8000-000000000042")]
    public void ReadIds_TakesTheEventIdAndTheOrderId(string payload, string eventId)
    {
        var (readEventId, orderId) = SagaEventParser.ReadIds(payload);

        readEventId.ShouldBe(Guid.Parse(eventId));
        orderId.ShouldBe(Guid.Parse("0192f0c8-0000-7000-8000-000000000002"));
    }

    // Same rule as Inventory (phase 6 step 4 security review): an empty id
    // must go to the DLQ, not into processed_messages.
    [Theory]
    [InlineData("0192f0c8-0000-7000-8000-000000000021", EmptyId)]
    [InlineData("0192f0c8-0000-7000-8000-000000000002", EmptyId)]
    public void ReadIds_WithAnEmptyId_Throws(string replaced, string with)
    {
        var payload = SagaFixtures.ReservationCreated.Replace(replaced, with, StringComparison.Ordinal);

        Should.Throw<JsonException>(() => SagaEventParser.ReadIds(payload));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "eventId": "0192f0c8-0000-7000-8000-000000000021" }""")]
    public void ReadIds_WithoutAnEnvelopeOrData_Throws(string payload) =>
        Should.Throw<JsonException>(() => SagaEventParser.ReadIds(payload));
}
