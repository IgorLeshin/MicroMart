using Order.Domain;

namespace Order.Application.Tests;

// FR-ORD-07: the saga deadline, now run by the orchestrator (docs/07).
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
    public async Task OverdueReservingAndChargingSagas_AreCancelledAsTimeoutWithCompensation()
    {
        var created = _repository.Seed(OrderStatus.Created, TestSupport.Now - Timeout - TimeSpan.FromSeconds(1));
        var confirmed = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now - Timeout - TimeSpan.FromMinutes(1));

        var result = await _handler.HandleAsync();

        result.Expired.ShouldBe(2);
        created.CancellationReason.ShouldBe(CancellationReason.Timeout);
        confirmed.CancellationReason.ShouldBe(CancellationReason.Timeout);
        _repository.Outbox.Count(m => m.Key == created.Id.ToString()).ShouldBe(1);
        _repository.Outbox.Where(m => m.Key == confirmed.Id.ToString()).Select(m => m.Type)
            .ShouldBe(["release-reservation", "refund-payment"]);
    }

    [Fact]
    public async Task SagasWithinTheTimeout_AreLeftAlone()
    {
        var fresh = _repository.Seed(OrderStatus.Created, TestSupport.Now - Timeout + TimeSpan.FromSeconds(1));

        (await _handler.HandleAsync()).Expired.ShouldBe(0);
        fresh.Status.ShouldBe(OrderStatus.Created);
    }

    // Paid is past the deadline's reach - a timeout must never cancel (and
    // refund) it.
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

    // docs/07 timeouts: a compensation unconfirmed for longer than the
    // deadline is reported, not retried or cancelled.
    [Fact]
    public async Task ACompensationUnconfirmedPastTheDeadline_IsReportedAndLeftAsIs()
    {
        var stuck = _repository.Seed(OrderStatus.Cancelled, TestSupport.Now - Timeout - TimeSpan.FromMinutes(1));
        _repository.Seed(OrderStatus.Cancelled, TestSupport.Now - TimeSpan.FromMinutes(1));

        var result = await _handler.HandleAsync();

        result.StuckCompensations.ShouldHaveSingleItem().OrderId.ShouldBe(stuck.Id);
        _repository.Sagas[stuck.Id].State.ShouldBe(SagaState.Compensating);
        _repository.Outbox.ShouldBeEmpty();
    }
}
