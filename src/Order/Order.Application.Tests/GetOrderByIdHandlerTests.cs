using Order.Domain;

namespace Order.Application.Tests;

public class GetOrderByIdHandlerTests
{
    private readonly FakeOrderRepository _repository = new();
    private readonly GetOrderByIdHandler _handler;

    public GetOrderByIdHandlerTests() => _handler = new GetOrderByIdHandler(_repository);

    [Fact]
    public async Task TheOwner_GetsTheOrder()
    {
        var owner = new OrderCaller(Guid.CreateVersion7(), IsAdmin: false);
        var order = _repository.Seed(OrderStatus.Created, TestSupport.Now, owner.UserId);

        (await _handler.HandleAsync(owner, order.Id)).ShouldNotBeNull();
    }

    [Fact]
    public async Task AnotherCustomer_GetsNothing()
    {
        var order = _repository.Seed(OrderStatus.Created, TestSupport.Now);

        (await _handler.HandleAsync(new OrderCaller(Guid.CreateVersion7(), IsAdmin: false), order.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task AnAdmin_GetsAnyUsersOrder()
    {
        var order = _repository.Seed(OrderStatus.Paid, TestSupport.Now);

        (await _handler.HandleAsync(new OrderCaller(Guid.CreateVersion7(), IsAdmin: true), order.Id)).ShouldNotBeNull();
    }

    [Fact]
    public async Task AnUnknownId_IsNothingEvenForAnAdmin() =>
        (await _handler.HandleAsync(new OrderCaller(Guid.CreateVersion7(), IsAdmin: true), Guid.CreateVersion7())).ShouldBeNull();
}
