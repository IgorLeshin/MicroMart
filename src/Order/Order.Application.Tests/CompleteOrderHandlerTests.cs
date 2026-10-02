using Order.Domain;

namespace Order.Application.Tests;

public class CompleteOrderHandlerTests
{
    private readonly FakeOrderRepository _repository = new();
    private readonly CompleteOrderHandler _handler;

    public CompleteOrderHandlerTests() =>
        _handler = new CompleteOrderHandler(new OrderTransitionRunner(_repository, TestSupport.FixedClock()));

    [Fact]
    public async Task APaidOrder_IsCompletedAndNothingIsSent()
    {
        var order = _repository.Seed(OrderStatus.Paid, TestSupport.Now);

        var result = await _handler.HandleAsync(order.Id);

        result.Status.ShouldBe(TransitionStatus.Applied);
        order.Status.ShouldBe(OrderStatus.Completed);
        _repository.Sagas[order.Id].State.ShouldBe(SagaState.Completed);
        _repository.Outbox.ShouldBeEmpty();
    }

    [Fact]
    public async Task AConfirmedOrder_IsNotAllowed()
    {
        var order = _repository.Seed(OrderStatus.Confirmed, TestSupport.Now);

        (await _handler.HandleAsync(order.Id)).Status.ShouldBe(TransitionStatus.NotAllowed);
    }

    [Fact]
    public async Task AnUnknownOrder_IsNotFound() =>
        (await _handler.HandleAsync(Guid.CreateVersion7())).Status.ShouldBe(TransitionStatus.NotFound);
}
