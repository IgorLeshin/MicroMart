using Order.Domain;

namespace Order.Domain.Tests;

public class OrderItemTests
{
    private static Money Price => Money.Create(9.99m, "EUR");

    [Fact]
    public void Constructor_WithValidData_SetsAllFields()
    {
        var productId = Guid.CreateVersion7();

        var item = new OrderItem(productId, "Widget", 3, Price);

        item.ProductId.ShouldBe(productId);
        item.ProductName.ShouldBe("Widget");
        item.Quantity.ShouldBe(3);
        item.UnitPrice.ShouldBe(Price);
    }

    [Fact]
    public void Constructor_WithEmptyProductId_Throws()
    {
        Should.Throw<ArgumentException>(() => new OrderItem(Guid.Empty, "Widget", 1, Price));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_WithBlankProductName_Throws(string name)
    {
        Should.Throw<ArgumentException>(() => new OrderItem(Guid.CreateVersion7(), name, 1, Price));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_WithQuantityBelowOne_Throws(int quantity)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new OrderItem(Guid.CreateVersion7(), "Widget", quantity, Price));
    }

    [Fact]
    public void Constructor_WithNullUnitPrice_Throws()
    {
        Should.Throw<ArgumentNullException>(() => new OrderItem(Guid.CreateVersion7(), "Widget", 1, null!));
    }
}
