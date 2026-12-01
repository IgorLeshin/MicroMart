using System.Text.Json.Nodes;
using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Order.Application;
using Order.Domain;

namespace Order.Infrastructure.Tests;

// The reply handlers as KafkaConsumerService calls them: a consumed message
// in, a saga step out, and a log line when the reply was late or unknown
// (docs/07 "Orchestration", races).
public sealed class SagaMessageHandlerTests : PostgresIntegrationTestBase
{
    private readonly ListLogger<ReservationOutcomeMessageHandler> _reservationLog = new();
    private readonly ListLogger<PaymentOutcomeMessageHandler> _paymentLog = new();

    private async Task<Guid> SeedAsync()
    {
        var now = TimeProvider.System.GetUtcNow();
        var order = CustomerOrder.Create(
            Guid.CreateVersion7(), [new OrderItem(Guid.CreateVersion7(), "Widget", 1, Money.Create(10m, "EUR"))], now);
        await using var context = CreateContext();
        await new OrderRepository(context).AddAsync(order, OrderSaga.Start(order.Id, now).Saga, [], Guid.CreateVersion7(), now, CancellationToken.None);
        return order.Id;
    }

    private async Task CancelAsync(Guid orderId)
    {
        await using var context = CreateContext();
        var repository = new OrderRepository(context);
        await new CancelOrderHandler(repository, new OrderTransitionRunner(repository, TimeProvider.System))
            .HandleAsync(new OrderCaller(Guid.CreateVersion7(), IsAdmin: true), orderId);
    }

    private async Task<OrderSaga> SagaAsync(Guid orderId)
    {
        await using var context = CreateContext();
        return await context.Sagas.AsNoTracking().SingleAsync(s => s.OrderId == orderId);
    }

    private async Task ReservationReplyAsync(string eventType, string fixture, Guid orderId)
    {
        await using var context = CreateContext();
        var repository = new OrderRepository(context);
        var handler = new ReservationOutcomeMessageHandler(
            new ReservationOutcomeHandler(new OrderTransitionRunner(repository, TimeProvider.System)), _reservationLog);
        await handler.HandleAsync(Consumed(eventType, "inventory.reservation.v1", fixture, orderId), CancellationToken.None);
    }

    private async Task PaymentReplyAsync(string eventType, string fixture, Guid orderId)
    {
        await using var context = CreateContext();
        var repository = new OrderRepository(context);
        var handler = new PaymentOutcomeMessageHandler(
            new PaymentOutcomeHandler(new OrderTransitionRunner(repository, TimeProvider.System)), _paymentLog);
        await handler.HandleAsync(Consumed(eventType, "payments.payment.v1", fixture, orderId), CancellationToken.None);
    }

    // The fixture, pointed at a seeded order and given a fresh eventId (the
    // fixtures share ids, and processed_messages would dedupe them).
    private static ConsumedEvent Consumed(string eventType, string topic, string fixture, Guid orderId)
    {
        var eventId = Guid.CreateVersion7();
        var envelope = JsonNode.Parse(fixture)!;
        envelope["eventId"] = eventId.ToString();
        envelope["data"]!["orderId"] = orderId.ToString();
        return new ConsumedEvent(eventId, eventType, topic, orderId.ToString(), envelope.ToJsonString());
    }

    [Fact]
    public async Task ReservationCreated_MovesTheSagaToCharging_Quietly()
    {
        var orderId = await SeedAsync();

        await ReservationReplyAsync("reservation.created", SagaFixtures.ReservationCreated, orderId);

        (await SagaAsync(orderId)).State.ShouldBe(SagaState.Charging);
        _reservationLog.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task BothCompensationReplies_EndTheSagaCompensated()
    {
        var orderId = await SeedAsync();
        await ReservationReplyAsync("reservation.created", SagaFixtures.ReservationCreated, orderId);
        await CancelAsync(orderId);

        await PaymentReplyAsync("payment.refunded", SagaFixtures.PaymentRefunded, orderId);
        await ReservationReplyAsync("reservation.released", SagaFixtures.ReservationReleased, orderId);

        (await SagaAsync(orderId)).State.ShouldBe(SagaState.Compensated);
    }

    // docs/07 races: logged with the saga state that made it late, not an error.
    [Fact]
    public async Task ALateReply_IsLoggedAsIgnoredWithTheSagaState()
    {
        var orderId = await SeedAsync();
        await CancelAsync(orderId);

        await ReservationReplyAsync("reservation.created", SagaFixtures.ReservationCreated, orderId);

        var entry = _reservationLog.Entries.ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Information);
        entry.Message.ShouldContain("Compensating");
    }

    [Fact]
    public async Task AReplyForAnUnknownOrder_IsAWarning()
    {
        await PaymentReplyAsync("payment.succeeded", SagaFixtures.PaymentSucceeded, Guid.CreateVersion7());

        _paymentLog.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
    }

    [Fact]
    public async Task PaymentSucceeded_MarksTheOrderPaid()
    {
        var orderId = await SeedAsync();
        await ReservationReplyAsync("reservation.created", SagaFixtures.ReservationCreated, orderId);

        await PaymentReplyAsync("payment.succeeded", SagaFixtures.PaymentSucceeded, orderId);

        (await SagaAsync(orderId)).State.ShouldBe(SagaState.Paid);
    }

    // Registration is per eventType; a type that reaches the wrong handler
    // is a wiring bug and must fail the message, not be swallowed.
    [Fact]
    public async Task AnUnexpectedType_Throws()
    {
        var orderId = await SeedAsync();

        await Should.ThrowAsync<InvalidOperationException>(() =>
            ReservationReplyAsync("payment.succeeded", SagaFixtures.ReservationCreated, orderId));
    }
}
