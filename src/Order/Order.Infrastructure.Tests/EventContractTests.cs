using System.Text.Json;
using Json.Schema;
using Order.Application;
using Order.Domain;

namespace Order.Infrastructure.Tests;

// docs/06: what Order sends is validated against the published schemas,
// and so are the fixtures its consumer is tested on.
public sealed class EventContractTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    private static CustomerOrder NewOrder() =>
        CustomerOrder.Create(Guid.CreateVersion7(), [new OrderItem(Guid.CreateVersion7(), "Widget", 3, Money.Create(4.5m, "EUR"))], Now);

    // reserve-stock is sent by POST /orders (no causing message); the
    // compensations by HTTP/deadline (none) or by payment.failed (one).
    [Theory]
    [InlineData(SagaCommand.ReserveStock, "reserve-stock.v1.json", false)]
    [InlineData(SagaCommand.ChargePayment, "charge-payment.v1.json", true)]
    [InlineData(SagaCommand.ReleaseReservation, "release-reservation.v1.json", false)]
    [InlineData(SagaCommand.ReleaseReservation, "release-reservation.v1.json", true)]
    [InlineData(SagaCommand.RefundPayment, "refund-payment.v1.json", false)]
    public void EveryCommand_MatchesItsSchema(SagaCommand command, string schemaFile, bool causedByReply) =>
        ShouldMatch(schemaFile, OrderCommands.Build(command, NewOrder(), causedByReply ? Guid.CreateVersion7() : null, Now).Payload);

    [Theory]
    [InlineData("reservation.created.v1.json", SagaFixtures.ReservationCreated)]
    [InlineData("reservation.rejected.v1.json", SagaFixtures.ReservationRejected)]
    [InlineData("reservation.released.v1.json", SagaFixtures.ReservationReleased)]
    [InlineData("payment.succeeded.v1.json", SagaFixtures.PaymentSucceeded)]
    [InlineData("payment.failed.v1.json", SagaFixtures.PaymentFailed)]
    [InlineData("payment.refunded.v1.json", SagaFixtures.PaymentRefunded)]
    public void EveryReplyFixture_MatchesItsSchema(string schemaFile, string fixture) =>
        ShouldMatch(schemaFile, fixture);

    // docs/06 "Commands (Kafka)": one command topic per recipient.
    [Theory]
    [InlineData(OrderCommands.ReserveStockType, "inventory.commands.v1")]
    [InlineData(OrderCommands.ReleaseReservationType, "inventory.commands.v1")]
    [InlineData(OrderCommands.ChargePaymentType, "payments.commands.v1")]
    [InlineData(OrderCommands.RefundPaymentType, "payments.commands.v1")]
    public void EveryCommand_GoesToItsRecipientsTopic(string type, string topic) =>
        OrderMessageTopics.ByType[type].ShouldBe(topic);

    [Fact]
    public void NothingIsSentToTheChoreographyTopic() =>
        OrderMessageTopics.ByType.Values.ShouldNotContain("orders.order.v1");

    // JsonSchema.Net registers every schema by its $id globally and refuses
    // to register the same $id twice, so each file is loaded once.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, JsonSchema> Schemas = new();

    private static void ShouldMatch(string schemaFile, string payload)
    {
        var schema = Schemas.GetOrAdd(schemaFile, file =>
            JsonSchema.FromText(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Contracts", file))));
        using var document = JsonDocument.Parse(payload);
        var result = schema.Evaluate(document.RootElement, new EvaluationOptions
        {
            RequireFormatValidation = true,
            OutputFormat = OutputFormat.List,
        });

        result.IsValid.ShouldBeTrue(string.Join("; ", (result.Details ?? []).SelectMany(d => d.Errors?.Values ?? Enumerable.Empty<string>())));
    }
}
