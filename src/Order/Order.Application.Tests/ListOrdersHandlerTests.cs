using Order.Domain;

namespace Order.Application.Tests;

public class ListOrdersHandlerTests
{
    private readonly FakeOrderRepository _repository = new();
    private readonly ListOrdersHandler _handler;

    public ListOrdersHandlerTests() => _handler = new ListOrdersHandler(_repository);

    [Fact]
    public async Task MineScope_ListsOnlyTheCallersOrders_EvenForAnAdmin()
    {
        var admin = new OrderCaller(Guid.CreateVersion7(), IsAdmin: true);
        var own = _repository.Seed(OrderStatus.Created, TestSupport.Now, admin.UserId);
        _repository.Seed(OrderStatus.Created, TestSupport.Now);

        var page = await _handler.HandleAsync(admin, new ListOrdersQuery());

        page.ShouldNotBeNull().Items.Select(o => o.Id).ShouldBe([own.Id]);
    }

    [Fact]
    public async Task AllScope_ForAnAdmin_ListsEveryUsersOrders()
    {
        var admin = new OrderCaller(Guid.CreateVersion7(), IsAdmin: true);
        _repository.Seed(OrderStatus.Created, TestSupport.Now);
        _repository.Seed(OrderStatus.Paid, TestSupport.Now);

        var page = await _handler.HandleAsync(admin, new ListOrdersQuery(AllUsers: true));

        page.ShouldNotBeNull().Total.ShouldBe(2);
    }

    [Fact]
    public async Task AllScope_ForACustomer_IsForbidden()
    {
        var customer = new OrderCaller(Guid.CreateVersion7(), IsAdmin: false);
        _repository.Seed(OrderStatus.Created, TestSupport.Now, customer.UserId);

        (await _handler.HandleAsync(customer, new ListOrdersQuery(AllUsers: true))).ShouldBeNull();
        _repository.ListCalls.ShouldBe(0);
    }

    [Fact]
    public async Task StatusFilter_NarrowsTheList()
    {
        var customer = new OrderCaller(Guid.CreateVersion7(), IsAdmin: false);
        var paid = _repository.Seed(OrderStatus.Paid, TestSupport.Now, customer.UserId);
        _repository.Seed(OrderStatus.Created, TestSupport.Now, customer.UserId);

        var page = await _handler.HandleAsync(customer, new ListOrdersQuery(Status: OrderStatus.Paid));

        page.ShouldNotBeNull().Items.Select(o => o.Id).ShouldBe([paid.Id]);
    }
}
