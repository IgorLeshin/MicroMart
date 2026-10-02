using Order.Domain;

namespace Order.Application.Tests;

// FR-ORD-07: the saga deadline.
public class ExpireOverdueOrdersHandlerTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    private readonly FakeOrderRepository _repository = new();
    private readonly ExpireOverdueOrdersHandler _handler;

    public ExpireOverdueOrdersHandlerTests()
    {
        var clock = TestSupport.FixedClock();
        _handler = new ExpireOverdueOrdersHandler(_repository, new OrderTransitionRunner(_repository, clock), clock, new SagaOptions(Timeout));
    }

    [Fact]
    public async Task OverdueCreatedAndConfirmedOrders_AreCancelledAsTimeout()
    {
        var created = _repository.Seed(OrderStatus.Created, TestSupport.Now - Timeout - TimeSpan.FromSeconds(1));
        var confirmed = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now - Timeout - TimeSpan.FromMinutes(1));

        var result = await _handler.HandleAsync();

        result.Expired.ShouldBe(2);
        created.CancellationReason.ShouldBe(CancellationReason.Timeout);
        confirmed.CancellationReason.ShouldBe(CancellationReason.Timeout);
        _repository.Outbox.Count.ShouldBe(2);
        _repository.Outbox.ShouldAllBe(e => e.Type == "order.cancelled");
    }

    [Fact]
    public async Task OrdersWithinTheTimeout_AreLeftAlone()
    {
        var fresh = _repository.Seed(OrderStatus.Created, TestSupport.Now - Timeout + TimeSpan.FromSeconds(1));

        (await _handler.HandleAsync()).Expired.ShouldBe(0);
        fresh.Status.ShouldBe(OrderStatus.Created);
    }

    // Paid is past the saga - a timeout must never cancel (and refund) it.
    [Fact]
    public async Task AnOldPaidOrder_IsNotTouched()
    {
        var paid = _repository.Seed(OrderStatus.Paid, TestSupport.Now - TimeSpan.FromHours(1));

        (await _handler.HandleAsync()).Expired.ShouldBe(0);
        paid.Status.ShouldBe(OrderStatus.Paid);
    }

    // Code + security review, step 5: the oldest order failing on every sweep
    // must not keep the younger ones from being cancelled.
    [Fact]
    public async Task AFailingOrder_IsSkippedAndTheRestOfTheBatchStillExpires()
    {
        var failing = _repository.Seed(OrderStatus.Created, TestSupport.Now - TimeSpan.FromHours(2));
        var healthy = _repository.Seed(OrderStatus.Created, TestSupport.Now - TimeSpan.FromHours(1));
        _repository.FailingOrderIds.Add(failing.Id);

        var result = await _handler.HandleAsync();

        result.Expired.ShouldBe(1);
        result.Failed.ShouldBe([failing.Id]);
        healthy.CancellationReason.ShouldBe(CancellationReason.Timeout);
    }
}
