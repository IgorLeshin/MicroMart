using System.Text.Json;
using Json.Schema;
using Order.Application;
using Order.Domain;

namespace Order.Infrastructure.Tests;

// docs/06: what Order publishes is validated against the published schemas,
// and so are the fixtures its consumer is tested on.
public sealed class EventContractTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    private static CustomerOrder NewOrder() =>
        CustomerOrder.Create(Guid.CreateVersion7(), [new OrderItem(Guid.CreateVersion7(), "Widget", 3, Money.Create(4.5m, "EUR"))], Now);

    [Fact]
    public void OrderConfirmed_MatchesTheSchema()
    {
        var order = NewOrder();
        order.Confirm();

        ShouldMatch("order.confirmed.v1.json", OrderEvents.Confirmed(order, Guid.CreateVersion7(), Now).Payload);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OrderCancelled_MatchesTheSchema_WithAndWithoutCausation(bool causedByEvent)
    {
        var order = NewOrder();
        order.Cancel(causedByEvent ? CancellationReason.OutOfStock : CancellationReason.CustomerRequest);

        ShouldMatch("order.cancelled.v1.json", OrderEvents.Cancelled(order, causedByEvent ? Guid.CreateVersion7() : null, Now).Payload);
    }

    [Fact]
    public void ReservationCreatedFixture_MatchesTheSchema() =>
        ShouldMatch("reservation.created.v1.json", SagaFixtures.ReservationCreated);

    [Fact]
    public void ReservationRejectedFixture_MatchesTheSchema() =>
        ShouldMatch("reservation.rejected.v1.json", SagaFixtures.ReservationRejected);

    [Fact]
    public void PaymentSucceededFixture_MatchesTheSchema() =>
        ShouldMatch("payment.succeeded.v1.json", SagaFixtures.PaymentSucceeded);

    [Fact]
    public void PaymentFailedFixture_MatchesTheSchema() =>
        ShouldMatch("payment.failed.v1.json", SagaFixtures.PaymentFailed);

    [Theory]
    [InlineData(OrderEvents.CreatedType)]
    [InlineData(OrderEvents.ConfirmedType)]
    [InlineData(OrderEvents.CancelledType)]
    public void EveryPublishedType_HasATopic(string eventType) =>
        OrderEventTopics.ByEventType[eventType].ShouldBe("orders.order.v1");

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
