using Order.Domain;

namespace Order.Application.Tests;

public class ReservationOutcomeHandlerTests
{
    private readonly FakeOrderRepository _repository = new();
    private readonly ReservationOutcomeHandler _handler;

    public ReservationOutcomeHandlerTests() =>
        _handler = new ReservationOutcomeHandler(new OrderTransitionRunner(_repository, TestSupport.FixedClock()));

    [Fact]
    public async Task Reserved_ConfirmsTheOrderAndSendsChargePayment()
    {
        var order = _repository.Seed(OrderStatus.Created, TestSupport.Now);
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleReservedAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        order.Status.ShouldBe(OrderStatus.Confirmed);
        _repository.Sagas[order.Id].State.ShouldBe(SagaState.Charging);
        _repository.ProcessedEventIds.ShouldContain(eventId);
        var queued = _repository.Outbox.ShouldHaveSingleItem();
        queued.Type.ShouldBe("charge-payment");
        queued.Key.ShouldBe(order.Id.ToString());
        var envelope = TestSupport.Envelope(queued);
        envelope.GetProperty("causationId").GetGuid().ShouldBe(eventId);
        envelope.GetProperty("data").GetProperty("totalAmount").GetProperty("amount").GetString().ShouldBe("25.00");
    }

    [Fact]
    public async Task Rejected_CancelsAsOutOfStockWithNothingToCompensate()
    {
        var order = _repository.Seed(OrderStatus.Created, TestSupport.Now);

        var result = await _handler.HandleRejectedAsync(Guid.CreateVersion7(), order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.CancellationReason.ShouldBe(CancellationReason.OutOfStock);
        _repository.Sagas[order.Id].State.ShouldBe(SagaState.Rejected);
        _repository.Outbox.ShouldBeEmpty();
    }

    // docs/07 races: reservation.created after a cancellation is ignored -
    // the release-reservation already behind it in the topic undoes it.
    [Fact]
    public async Task Reserved_AfterACancellation_IsIgnoredButMarkedProcessed()
    {
        var order = _repository.Seed(OrderStatus.Cancelled, TestSupport.Now);
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleReservedAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.NotAllowed);
        result.Saga!.State.ShouldBe(SagaState.Compensating);
        order.Status.ShouldBe(OrderStatus.Cancelled);
        _repository.Outbox.ShouldBeEmpty();
        _repository.ProcessedEventIds.ShouldContain(eventId);
    }

    [Fact]
    public async Task Released_ConfirmsTheStockCompensation()
    {
        var order = _repository.Seed(OrderStatus.Cancelled, TestSupport.Now);

        var result = await _handler.HandleReleasedAsync(Guid.CreateVersion7(), order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        _repository.Sagas[order.Id].State.ShouldBe(SagaState.Compensated);
        _repository.Outbox.ShouldBeEmpty();
    }

    [Fact]
    public async Task Released_WhenNoReleaseWasAwaited_IsIgnored()
    {
        var order = _repository.Seed(OrderStatus.Paid, TestSupport.Now);

        var result = await _handler.HandleReleasedAsync(Guid.CreateVersion7(), order.Id);

        result.Status.ShouldBe(TransitionStatus.NotAllowed);
        _repository.Sagas[order.Id].State.ShouldBe(SagaState.Paid);
    }

    // docs/07 "Transition from choreography": an order that was final before orchestration has
    // no saga; a stray reply about it is ignored, not an error.
    [Fact]
    public async Task AReplyForAnOrderWithoutSaga_IsIgnored()
    {
        var order = _repository.SeedWithoutSaga(OrderStatus.Cancelled, TestSupport.Now);

        var result = await _handler.HandleReleasedAsync(Guid.CreateVersion7(), order.Id);

        result.Status.ShouldBe(TransitionStatus.NotAllowed);
        result.Saga.ShouldBeNull();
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

    // The order and its saga always move together; if they ever disagree
    // it is a bug - the message must fail (retries, DLQ), not half-apply.
    [Fact]
    public async Task AnOrderThatDisagreesWithItsSaga_Throws()
    {
        var order = _repository.SeedWithoutSaga(OrderStatus.Confirmed, TestSupport.Now);
        _repository.Sagas.Add(order.Id, OrderSaga.Start(order.Id, TestSupport.Now).Saga);

        await Should.ThrowAsync<InvalidOperationException>(() => _handler.HandleReservedAsync(Guid.CreateVersion7(), order.Id));
        _repository.SaveCalls.ShouldBe(0);
    }
}
