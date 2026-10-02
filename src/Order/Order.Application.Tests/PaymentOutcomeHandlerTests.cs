using Order.Domain;

namespace Order.Application.Tests;

public class PaymentOutcomeHandlerTests
{
    private readonly FakeOrderRepository _repository = new();
    private readonly PaymentOutcomeHandler _handler;

    public PaymentOutcomeHandlerTests() =>
        _handler = new PaymentOutcomeHandler(new OrderTransitionRunner(_repository, TestSupport.FixedClock()));

    // Paid publishes nothing: order.paid has no consumer (docs/07, YAGNI).
    [Fact]
    public async Task Succeeded_MarksTheOrderPaidWithoutPublishing()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleSucceededAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        order.Status.ShouldBe(OrderStatus.Paid);
        _repository.ProcessedEventIds.ShouldContain(eventId);
        _repository.Outbox.ShouldBeEmpty();
    }

    [Fact]
    public async Task Failed_CancelsAsPaymentFailedAndQueuesOrderCancelled()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleFailedAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.CancellationReason.ShouldBe(CancellationReason.PaymentFailed);
        var queued = _repository.Outbox.ShouldHaveSingleItem();
        queued.Key.ShouldBe(order.Id.ToString());
        var envelope = TestSupport.Envelope(queued);
        envelope.GetProperty("eventType").GetString().ShouldBe("order.cancelled");
        envelope.GetProperty("causationId").GetGuid().ShouldBe(eventId);
        envelope.GetProperty("data").GetProperty("reason").GetString().ShouldBe("PaymentFailed");
    }

    // docs/07 races: the deadline cancelled a Confirmed order while Payment
    // was charging. payment.succeeded is ignored here; Payment refunds on the
    // order.cancelled it reads next in orders.order.v1.
    [Fact]
    public async Task Succeeded_ForAnOrderCancelledByTheDeadline_IsIgnoredButMarkedProcessed()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);
        order.Cancel(CancellationReason.Timeout);
        var eventId = Guid.CreateVersion7();

        var result = await _handler.HandleSucceededAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.NotAllowed);
        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.CancellationReason.ShouldBe(CancellationReason.Timeout);
        _repository.ProcessedEventIds.ShouldContain(eventId);
        _repository.Outbox.ShouldBeEmpty();
    }

    // A customer cancellation got there first: no second order.cancelled.
    [Fact]
    public async Task Failed_ForAnAlreadyCancelledOrder_KeepsTheFirstReasonAndPublishesNothing()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);
        order.Cancel(CancellationReason.CustomerRequest);

        await _handler.HandleFailedAsync(Guid.CreateVersion7(), order.Id);

        order.CancellationReason.ShouldBe(CancellationReason.CustomerRequest);
        _repository.Outbox.ShouldBeEmpty();
    }

    // payment.failed can never follow payment.succeeded for one order (one
    // payment per order), but a forged or misrouted one must not undo Paid.
    [Fact]
    public async Task Failed_ForAPaidOrder_KeepsItPaidAndPublishesNothing()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);
        order.MarkPaid();

        var result = await _handler.HandleFailedAsync(Guid.CreateVersion7(), order.Id);

        result.Status.ShouldBe(TransitionStatus.NotAllowed);
        order.Status.ShouldBe(OrderStatus.Paid);
        _repository.Outbox.ShouldBeEmpty();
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
