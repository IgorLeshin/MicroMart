using Payment.Application;
using Payment.Domain;

namespace Payment.Infrastructure.Tests;

// docs/06: both sides of every Payment event are checked against the
// published schemas - the fixtures the parsers are tested on (consumed
// events) and what PaymentEvents actually builds (published events).
public sealed class EventContractTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Money Amount = Money.Create(12.50m, "EUR");

    [Fact]
    public void ChargePaymentParserFixture_MatchesTheSchema() =>
        ContractSchema.ShouldMatch("charge-payment.v1.json", ChargePaymentCommandParserTests.Payload);

    [Fact]
    public void RefundPaymentParserFixture_MatchesTheSchema() =>
        ContractSchema.ShouldMatch("refund-payment.v1.json", RefundPaymentCommandParserTests.Payload);

    [Fact]
    public void PaymentSucceeded_MatchesTheSchema()
    {
        var payment = OrderPayment.Succeeded(Guid.CreateVersion7(), Amount, Now);

        ContractSchema.ShouldMatch("payment.succeeded.v1.json", PaymentEvents.For(payment, Guid.CreateVersion7(), Now).Payload);
    }

    // Whole amounts too: "10.00", not "10" - the schema demands two places.
    [Fact]
    public void PaymentSucceeded_WithAWholeAmount_MatchesTheSchema()
    {
        var payment = OrderPayment.Succeeded(Guid.CreateVersion7(), Money.Create(10m, "EUR"), Now);

        ContractSchema.ShouldMatch("payment.succeeded.v1.json", PaymentEvents.For(payment, Guid.CreateVersion7(), Now).Payload);
    }

    [Theory]
    [InlineData(PaymentFailureReason.Declined)]
    [InlineData(PaymentFailureReason.ProviderTimeout)]
    [InlineData(PaymentFailureReason.ProviderError)]
    public void PaymentFailed_MatchesTheSchema(PaymentFailureReason reason)
    {
        var payment = OrderPayment.Failed(Guid.CreateVersion7(), Amount, reason, Now);

        ContractSchema.ShouldMatch("payment.failed.v1.json", PaymentEvents.For(payment, Guid.CreateVersion7(), Now).Payload);
    }

    [Fact]
    public void PaymentRefunded_MatchesTheSchema_BothOutcomes()
    {
        var refunded = OrderPayment.Succeeded(Guid.CreateVersion7(), Amount, Now);
        refunded.MarkRefunded(Now);

        ContractSchema.ShouldMatch("payment.refunded.v1.json", PaymentEvents.Refunded(refunded.OrderId, refunded, Guid.CreateVersion7(), Now).Payload);
        ContractSchema.ShouldMatch("payment.refunded.v1.json", PaymentEvents.Refunded(Guid.CreateVersion7(), null, Guid.CreateVersion7(), Now).Payload);
    }

    // The relay leaves a type with no topic unpublished forever (only a log
    // line) - this catches a new event type added without its topic.
    [Theory]
    [InlineData(PaymentEvents.SucceededType)]
    [InlineData(PaymentEvents.FailedType)]
    [InlineData(PaymentEvents.RefundedType)]
    public void EveryPublishedType_HasATopic(string eventType) =>
        PaymentEventTopics.ByEventType[eventType].ShouldBe("payments.payment.v1");
}
