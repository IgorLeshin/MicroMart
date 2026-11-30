using System.Text.Json;
using Order.Domain;

namespace Order.Application.Tests;

public class CancelOrderHandlerTests
{
    private readonly FakeOrderRepository _repository = new();
    private readonly CancelOrderHandler _handler;

    public CancelOrderHandlerTests() =>
        _handler = new CancelOrderHandler(_repository, new OrderTransitionRunner(_repository, TestSupport.FixedClock()));

    // Confirmed: the charge may be in flight, so both compensations are sent.
    [Fact]
    public async Task TheOwner_CancelsAndBothCompensationsAreSentWithoutCausation()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);

        var result = await _handler.HandleAsync(new OrderCaller(order.UserId, IsAdmin: false), order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        order.CancellationReason.ShouldBe(CancellationReason.CustomerRequest);
        result.Saga!.State.ShouldBe(SagaState.Compensating);
        _repository.Outbox.Select(m => m.Type).ShouldBe(["release-reservation", "refund-payment"]);
        _repository.Outbox.ShouldAllBe(m => TestSupport.Envelope(m).GetProperty("causationId").ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task ACreatedOrder_OnlyReleases()
    {
        var order = _repository.Seed(OrderStatus.Created, TestSupport.Now);

        await _handler.HandleAsync(new OrderCaller(order.UserId, IsAdmin: false), order.Id);

        _repository.Outbox.ShouldHaveSingleItem().Type.ShouldBe("release-reservation");
    }

    // FR-IDN-03: another customer must not learn the order exists.
    [Fact]
    public async Task AnotherCustomer_GetsNotFoundAndChangesNothing()
    {
        var order = _repository.Seed(OrderStatus.Created, TestSupport.Now);

        var result = await _handler.HandleAsync(new OrderCaller(Guid.CreateVersion7(), IsAdmin: false), order.Id);

        result.Status.ShouldBe(TransitionStatus.NotFound);
        order.Status.ShouldBe(OrderStatus.Created);
        _repository.SaveCalls.ShouldBe(0);
    }

    [Fact]
    public async Task AnAdmin_MayCancelAnyOrder()
    {
        var order = _repository.Seed(OrderStatus.Paid, TestSupport.Now);

        var result = await _handler.HandleAsync(new OrderCaller(Guid.CreateVersion7(), IsAdmin: true), order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        order.Status.ShouldBe(OrderStatus.Cancelled);
    }

    [Fact]
    public async Task AnAlreadyCancelledOrder_ReturnsItAndSendsNothing()
    {
        var order = _repository.Seed(OrderStatus.Cancelled, TestSupport.Now);

        var result = await _handler.HandleAsync(new OrderCaller(order.UserId, IsAdmin: false), order.Id);

        result.Status.ShouldBe(TransitionStatus.AlreadyInState);
        result.Order.ShouldBe(order);
        _repository.Outbox.ShouldBeEmpty();
    }

    // docs/07 "Transition from choreography": orders cancelled before orchestration have no saga;
    // repeating the cancellation still answers 200, it never needs one.
    [Fact]
    public async Task AnOrderCancelledBeforeOrchestration_StillAnswersAlreadyInState()
    {
        var order = _repository.SeedWithoutSaga(OrderStatus.Cancelled, TestSupport.Now);

        var result = await _handler.HandleAsync(new OrderCaller(order.UserId, IsAdmin: false), order.Id);

        result.Status.ShouldBe(TransitionStatus.AlreadyInState);
    }

    [Fact]
    public async Task ACompletedOrder_IsNotAllowed()
    {
        var order = _repository.Seed(OrderStatus.Completed, TestSupport.Now);

        var result = await _handler.HandleAsync(new OrderCaller(order.UserId, IsAdmin: false), order.Id);

        result.Status.ShouldBe(TransitionStatus.NotAllowed);
        order.Status.ShouldBe(OrderStatus.Completed);
    }
}
