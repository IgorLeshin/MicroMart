using Order.Domain;

namespace Order.Application.Tests;

public class PaymentOutcomeHandlerTests
{
    private readonly FakeOrderRepository _repository = new();
    private readonly PaymentOutcomeHandler _handler;

    public PaymentOutcomeHandlerTests() =>
        _handler = new PaymentOutcomeHandler(new OrderTransitionRunner(_repository, TestSupport.FixedClock()));

    [Fact]
    public async Task Succeeded_MarksTheOrderPaidAndSendsNothing()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleSucceededAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        order.Status.ShouldBe(OrderStatus.Paid);
        _repository.Sagas[order.Id].State.ShouldBe(SagaState.Paid);
        _repository.ProcessedEventIds.ShouldContain(eventId);
        _repository.Outbox.ShouldBeEmpty();
    }

    // Nothing was charged, so only the reservation is compensated.
    [Fact]
    public async Task Failed_CancelsAsPaymentFailedAndSendsReleaseReservation()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleFailedAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        order.CancellationReason.ShouldBe(CancellationReason.PaymentFailed);
        var saga = _repository.Sagas[order.Id];
        saga.State.ShouldBe(SagaState.Compensating);
        saga.RefundPending.ShouldBeFalse();
        var queued = _repository.Outbox.ShouldHaveSingleItem();
        queued.Type.ShouldBe("release-reservation");
        TestSupport.Envelope(queued).GetProperty("causationId").GetGuid().ShouldBe(eventId);
    }

    // docs/07 races: the deadline cancelled the saga while Payment was
    // charging; payment.succeeded is ignored here - refund-payment, already
    // behind charge-payment in payments.commands.v1, undoes it.
    [Fact]
    public async Task Succeeded_AfterTheDeadline_IsIgnoredButMarkedProcessed()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);
        _repository.CancelBoth(order, CancellationReason.Timeout);
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleSucceededAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.NotAllowed);
        order.CancellationReason.ShouldBe(CancellationReason.Timeout);
        _repository.ProcessedEventIds.ShouldContain(eventId);
        _repository.Outbox.ShouldBeEmpty();
    }

    // Security review, step 11: the refund already answered NothingToRefund
    // when the overlapping charge succeeded - refund again, the order stays
    // Cancelled (no disagreement exception, no Paid).
    [Fact]
    public async Task Succeeded_AfterTheRefundWasAnswered_SendsRefundAgain()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);
        _repository.CancelBoth(order, CancellationReason.CustomerRequest);
        await _handler.HandleRefundedAsync(Guid.CreateVersion7(), order.Id);
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleSucceededAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        order.Status.ShouldBe(OrderStatus.Cancelled);
        _repository.Sagas[order.Id].RefundPending.ShouldBeTrue();
        var queued = _repository.Outbox.ShouldHaveSingleItem();
        queued.Type.ShouldBe("refund-payment");
        TestSupport.Envelope(queued).GetProperty("causationId").GetGuid().ShouldBe(eventId);
    }

    [Fact]
    public async Task Failed_AfterACustomerCancellation_KeepsTheFirstReasonAndSendsNothing()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);
        _repository.CancelBoth(order, CancellationReason.CustomerRequest);

        await _handler.HandleFailedAsync(Guid.CreateVersion7(), order.Id);

        order.CancellationReason.ShouldBe(CancellationReason.CustomerRequest);
        _repository.Outbox.ShouldBeEmpty();
    }

    // One payment per order, so payment.failed never follows succeeded - but
    // a forged or misrouted one must not undo Paid.
    [Fact]
    public async Task Failed_ForAPaidOrder_KeepsItPaid()
    {
        var order = _repository.Seed(OrderStatus.Paid, TestSupport.Now);

        var result = await _handler.HandleFailedAsync(Guid.CreateVersion7(), order.Id);

        result.Status.ShouldBe(TransitionStatus.NotAllowed);
        order.Status.ShouldBe(OrderStatus.Paid);
        _repository.Outbox.ShouldBeEmpty();
    }

    [Fact]
    public async Task Refunded_AndReleased_EndTheSagaCompensated()
    {
        var order = _repository.Seed(OrderStatus.Paid, TestSupport.Now);
        _repository.CancelBoth(order, CancellationReason.CustomerRequest);

        (await _handler.HandleRefundedAsync(Guid.CreateVersion7(), order.Id)).Status.ShouldBe(TransitionStatus.Applied);
        _repository.Sagas[order.Id].State.ShouldBe(SagaState.Compensating);

        var reservations = new ReservationOutcomeHandler(new OrderTransitionRunner(_repository, TestSupport.FixedClock()));
        await reservations.HandleReleasedAsync(Guid.CreateVersion7(), order.Id);
        _repository.Sagas[order.Id].State.ShouldBe(SagaState.Compensated);
    }

    [Fact]
    public async Task Succeeded_ForAnUnknownOrder_IsNotFoundButMarkedProcessed()
    {
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleSucceededAsync(eventId, Guid.CreateVersion7());

        result.Status.ShouldBe(TransitionStatus.NotFound);
        _repository.ProcessedEventIds.ShouldContain(eventId);
    }

    [Fact]
    public async Task Succeeded_Redelivered_IsADuplicate()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);
        var eventId = Guid.CreateVersion7();
        await _handler.HandleSucceededAsync(eventId, order.Id);

        var result = await _handler.HandleSucceededAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.Duplicate);
        order.Status.ShouldBe(OrderStatus.Paid);
    }
}
