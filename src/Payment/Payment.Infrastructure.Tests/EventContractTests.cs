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
    public void OrderConfirmedParserFixture_MatchesTheSchema() =>
        ContractSchema.ShouldMatch("order.confirmed.v1.json", OrderConfirmedEventParserTests.Payload);

    [Fact]
    public void OrderCancelledParserFixture_MatchesTheSchema() =>
        ContractSchema.ShouldMatch("order.cancelled.v1.json", OrderCancelledEventParserTests.Payload);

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

    // The relay leaves a type with no topic unpublished forever (only a log
    // line) - this catches a new event type added without its topic.
    [Theory]
    [InlineData(PaymentEvents.SucceededType)]
    [InlineData(PaymentEvents.FailedType)]
    public void EveryPublishedType_HasATopic(string eventType) =>
        PaymentEventTopics.ByEventType[eventType].ShouldBe("payments.payment.v1");
}
