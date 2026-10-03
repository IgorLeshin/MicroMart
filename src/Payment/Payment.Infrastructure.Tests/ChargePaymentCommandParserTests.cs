using System.Text.Json;

namespace Payment.Infrastructure.Tests;

public sealed class ChargePaymentCommandParserTests
{
    // Internal: EventContractTests proves this fixture is itself a
    // contract-valid charge-payment message.
    internal const string Payload = """
        {
          "eventId": "0192f0c8-0000-7000-8000-000000000021",
          "eventType": "charge-payment",
          "eventVersion": 1,
          "occurredAt": "2026-10-02T10:15:00Z",
          "producer": "order-service",
          "correlationId": "0192f0c8-0000-7000-8000-000000000002",
          "causationId": "0192f0c8-0000-7000-8000-000000000020",
          "data": {
            "orderId": "0192f0c8-0000-7000-8000-000000000002",
            "userId": "0192f0c8-0000-7000-8000-000000000003",
            "totalAmount": { "amount": "12.50", "currency": "EUR" }
          }
        }
        """;

    [Fact]
    public void Parse_WithAValidPayload_ExtractsIdsAndAmount()
    {
        var command = ChargePaymentCommandParser.Parse(Payload);

        command.EventId.ShouldBe(Guid.Parse("0192f0c8-0000-7000-8000-000000000021"));
        command.OrderId.ShouldBe(Guid.Parse("0192f0c8-0000-7000-8000-000000000002"));
        command.Amount.Amount.ShouldBe(12.50m);
        command.Amount.Currency.ShouldBe("EUR");
    }

    [Fact]
    public void Parse_WithMalformedJson_ThrowsJsonException() =>
        Should.Throw<JsonException>(() => ChargePaymentCommandParser.Parse("not json"));

    [Theory]
    [InlineData("0192f0c8-0000-7000-8000-000000000021", "00000000-0000-0000-0000-000000000000")]
    [InlineData("00000000-0000-0000-0000-000000000000", "0192f0c8-0000-7000-8000-000000000002")]
    public void Parse_WithAnEmptyEventIdOrOrderId_ThrowsJsonException(string eventId, string orderId)
    {
        var payload = Payload
            .Replace("0192f0c8-0000-7000-8000-000000000021", eventId, StringComparison.Ordinal)
            .Replace("\"orderId\": \"0192f0c8-0000-7000-8000-000000000002\"", "\"orderId\": \"" + orderId + "\"", StringComparison.Ordinal);

        Should.Throw<JsonException>(() => ChargePaymentCommandParser.Parse(payload));
    }

    [Fact]
    public void Parse_WithoutTotalAmount_ThrowsJsonException() =>
        Should.Throw<JsonException>(() => ChargePaymentCommandParser.Parse(
            Payload.Replace("\"totalAmount\": { \"amount\": \"12.50\", \"currency\": \"EUR\" }", "\"other\": 1", StringComparison.Ordinal)));

    // The schema pattern ^[0-9]+[.][0-9]{2}$; decimal.Parse alone would take
    // most of these.
    [Theory]
    [InlineData("12.5")]
    [InlineData("12")]
    [InlineData("-12.50")]
    [InlineData("1e3")]
    [InlineData(" 12.50")]
    [InlineData("12.50\n")]
    [InlineData("99999999999999999999999999999999.00")]
    [InlineData("12345678901234567.00")]
    public void Parse_WithAnAmountOutsideTheSchemaPattern_ThrowsJsonException(string amount) =>
        Should.Throw<JsonException>(() => ChargePaymentCommandParser.Parse(
            Payload.Replace("\"12.50\"", JsonSerializer.Serialize(amount), StringComparison.Ordinal)));

    // The largest amount payments.amount (numeric(18,2)) can store.
    [Fact]
    public void Parse_WithSixteenIntegerDigits_IsAccepted() =>
        ChargePaymentCommandParser.Parse(Payload.Replace("\"12.50\"", "\"9999999999999999.99\"", StringComparison.Ordinal))
            .Amount.Amount.ShouldBe(9999999999999999.99m);

    [Fact]
    public void Parse_WithAnInvalidCurrency_ThrowsJsonException() =>
        Should.Throw<JsonException>(() => ChargePaymentCommandParser.Parse(
            Payload.Replace("\"EUR\"", "\"E1R\"", StringComparison.Ordinal)));
}
