using System.Text.Json;
using Order.Domain;

namespace Order.Application.Tests;

public class CancelOrderHandlerTests
{
    private readonly FakeOrderRepository _repository = new();
    private readonly CancelOrderHandler _handler;

    public CancelOrderHandlerTests() =>
        _handler = new CancelOrderHandler(_repository, new OrderTransitionRunner(_repository, TestSupport.FixedClock()));

    [Fact]
    public async Task TheOwner_CancelsAndOrderCancelledIsQueuedWithoutCausation()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);

        var result = await _handler.HandleAsync(new OrderCaller(order.UserId, IsAdmin: false), order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        order.CancellationReason.ShouldBe(CancellationReason.CustomerRequest);
        var envelope = TestSupport.Envelope(_repository.Outbox.ShouldHaveSingleItem());
        envelope.GetProperty("causationId").ValueKind.ShouldBe(JsonValueKind.Null);
        envelope.GetProperty("data").GetProperty("reason").GetString().ShouldBe("CustomerRequest");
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
    public async Task AnAlreadyCancelledOrder_ReturnsItAndPublishesNothing()
    {
        var order = _repository.Seed(OrderStatus.Cancelled, TestSupport.Now);

        var result = await _handler.HandleAsync(new OrderCaller(order.UserId, IsAdmin: false), order.Id);

        result.Status.ShouldBe(TransitionStatus.AlreadyInState);
        result.Order.ShouldBe(order);
        _repository.Outbox.ShouldBeEmpty();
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
