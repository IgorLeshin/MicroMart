using Order.Domain;

namespace Order.Application.Tests;

public class ReservationOutcomeHandlerTests
{
    private readonly FakeOrderRepository _repository = new();
    private readonly ReservationOutcomeHandler _handler;

    public ReservationOutcomeHandlerTests() =>
        _handler = new ReservationOutcomeHandler(new OrderTransitionRunner(_repository, TestSupport.FixedClock()));

    [Fact]
    public async Task Reserved_ConfirmsTheOrderAndQueuesOrderConfirmed()
    {
        var order = _repository.Seed(OrderStatus.Created, TestSupport.Now);
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleReservedAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        order.Status.ShouldBe(OrderStatus.Confirmed);
        _repository.ProcessedEventIds.ShouldContain(eventId);
        var queued = _repository.Outbox.ShouldHaveSingleItem();
        queued.Type.ShouldBe("order.confirmed");
        queued.Key.ShouldBe(order.Id.ToString());
        var envelope = TestSupport.Envelope(queued);
        envelope.GetProperty("causationId").GetGuid().ShouldBe(eventId);
        envelope.GetProperty("data").GetProperty("totalAmount").GetProperty("amount").GetString().ShouldBe("25.00");
    }

    [Fact]
    public async Task Rejected_CancelsAsOutOfStockAndQueuesOrderCancelled()
    {
        var order = _repository.Seed(OrderStatus.Created, TestSupport.Now);
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleRejectedAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.CancellationReason.ShouldBe(CancellationReason.OutOfStock);
        var envelope = TestSupport.Envelope(_repository.Outbox.ShouldHaveSingleItem());
        envelope.GetProperty("eventType").GetString().ShouldBe("order.cancelled");
        envelope.GetProperty("causationId").GetGuid().ShouldBe(eventId);
        envelope.GetProperty("data").GetProperty("reason").GetString().ShouldBe("OutOfStock");
    }

    // docs/07 races: reservation.created after the deadline already cancelled
    // the order is ignored; Inventory releases on the order.cancelled it sees
    // next in the partition.
    [Fact]
    public async Task Reserved_ForACancelledOrder_IsIgnoredButMarkedProcessed()
    {
        var order = _repository.Seed(OrderStatus.Cancelled, TestSupport.Now);
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleReservedAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.NotAllowed);
        order.Status.ShouldBe(OrderStatus.Cancelled);
        _repository.Outbox.ShouldBeEmpty();
        _repository.ProcessedEventIds.ShouldContain(eventId);
    }

    [Fact]
    public async Task AnAlreadyProcessedEvent_ChangesNothing()
    {
        var order = _repository.Seed(OrderStatus.Created, TestSupport.Now);
        var eventId = Guid.CreateVersion7();
        _repository.ProcessedEventIds.Add(eventId);

        var result = await _handler.HandleReservedAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.Duplicate);
        order.Status.ShouldBe(OrderStatus.Created);
        _repository.SaveCalls.ShouldBe(0);
    }

    [Fact]
    public async Task AnEventForAnUnknownOrder_IsMarkedProcessed()
    {
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleRejectedAsync(eventId, Guid.CreateVersion7());

        result.Status.ShouldBe(TransitionStatus.NotFound);
        _repository.ProcessedEventIds.ShouldContain(eventId);
        _repository.Outbox.ShouldBeEmpty();
    }

    [Fact]
    public async Task AConflictOnEveryAttempt_GivesUpAfterTheLimit()
    {
        var order = _repository.Seed(OrderStatus.Created, TestSupport.Now);
        _repository.ConflictsToThrow = int.MaxValue;

        await Should.ThrowAsync<OrderConcurrencyException>(() => _handler.HandleReservedAsync(Guid.CreateVersion7(), order.Id));
        _repository.SaveCalls.ShouldBe(OrderTransitionRunner.MaxAttempts);
    }
}
