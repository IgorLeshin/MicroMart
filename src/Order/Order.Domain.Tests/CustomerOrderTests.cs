using Order.Domain;

namespace Order.Domain.Tests;

public class CustomerOrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 26, 12, 0, 0, TimeSpan.Zero);

    private static OrderItem MakeItem(int quantity = 1, decimal unitPrice = 10m, string currency = "EUR") =>
        new(Guid.CreateVersion7(), "Widget", quantity, Money.Create(unitPrice, currency));

    [Fact]
    public void Create_WithValidData_StartsAsCreatedWithComputedTotal()
    {
        var userId = Guid.CreateVersion7();
        var items = new[] { MakeItem(quantity: 2, unitPrice: 10m), MakeItem(quantity: 1, unitPrice: 5m) };

        var order = CustomerOrder.Create(userId, items, Now);

        order.UserId.ShouldBe(userId);
        order.Status.ShouldBe(OrderStatus.Created);
        order.Items.Count.ShouldBe(2);
        order.TotalAmount.Amount.ShouldBe(25m);
        order.TotalAmount.Currency.ShouldBe("EUR");
        order.CreatedAt.ShouldBe(Now);
    }

    [Fact]
    public void Create_AssignsAFreshId()
    {
        var order1 = CustomerOrder.Create(Guid.CreateVersion7(), [MakeItem()], Now);
        var order2 = CustomerOrder.Create(Guid.CreateVersion7(), [MakeItem()], Now);

        order1.Id.ShouldNotBe(Guid.Empty);
        order1.Id.ShouldNotBe(order2.Id);
    }

    [Fact]
    public void Create_WithEmptyUserId_Throws()
    {
        Should.Throw<ArgumentException>(() => CustomerOrder.Create(Guid.Empty, [MakeItem()], Now));
    }

    [Fact]
    public void Create_WithNoItems_Throws()
    {
        Should.Throw<ArgumentException>(() => CustomerOrder.Create(Guid.CreateVersion7(), [], Now));
    }

    [Fact]
    public void Create_WithMixedCurrencies_Throws()
    {
        var items = new[] { MakeItem(currency: "EUR"), MakeItem(currency: "USD") };

        Should.Throw<ArgumentException>(() => CustomerOrder.Create(Guid.CreateVersion7(), items, Now));
    }
}
