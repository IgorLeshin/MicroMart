using Inventory.Domain;

namespace Inventory.Domain.Tests;

public class StockTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithValidData_SetsQuantityAndUpdatedAt()
    {
        var productId = Guid.CreateVersion7();

        var stock = Stock.Create(productId, 10, Now);

        stock.ProductId.ShouldBe(productId);
        stock.Quantity.ShouldBe(10);
        stock.UpdatedAt.ShouldBe(Now);
    }

    [Fact]
    public void Create_WithEmptyProductId_Throws()
    {
        Should.Throw<ArgumentException>(() => Stock.Create(Guid.Empty, 10, Now));
    }

    [Fact]
    public void Create_WithNegativeQuantity_Throws()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Stock.Create(Guid.CreateVersion7(), -1, Now));
    }

    [Fact]
    public void Set_ReplacesQuantityAbsolutely()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 10, Now);
        var later = Now.AddHours(1);

        stock.Set(3, later);

        stock.Quantity.ShouldBe(3);
        stock.UpdatedAt.ShouldBe(later);
    }

    [Fact]
    public void Set_WithNegativeQuantity_Throws()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 10, Now);

        Should.Throw<ArgumentOutOfRangeException>(() => stock.Set(-1, Now));
    }

    [Fact]
    public void Reserve_WithinAvailableStock_ReducesQuantity()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 10, Now);
        var later = Now.AddHours(1);

        stock.Reserve(4, later);

        stock.Quantity.ShouldBe(6);
        stock.UpdatedAt.ShouldBe(later);
    }

    [Fact]
    public void Reserve_ExactlyAvailableStock_ReachesZero()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 5, Now);

        stock.Reserve(5, Now);

        stock.Quantity.ShouldBe(0);
    }

    // FR-INV-03: a shortage is decided before any Stock is touched
    // (Reservation.TryReserve) - reaching Reserve with too little stock is a
    // bug in the caller, so it throws instead of clamping like FR-INV-04 did.
    [Fact]
    public void Reserve_BeyondAvailableStock_ThrowsAndKeepsQuantity()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 3, Now);

        Should.Throw<InvalidOperationException>(() => stock.Reserve(5, Now));
        stock.Quantity.ShouldBe(3);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Reserve_WithNonPositiveAmount_Throws(int amount)
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 5, Now);

        Should.Throw<ArgumentOutOfRangeException>(() => stock.Reserve(amount, Now));
    }

    [Fact]
    public void Release_ReturnsUnitsToAvailableStock()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 2, Now);
        var later = Now.AddHours(1);

        stock.Release(3, later);

        stock.Quantity.ShouldBe(5);
        stock.UpdatedAt.ShouldBe(later);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Release_WithNonPositiveAmount_Throws(int amount)
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 5, Now);

        Should.Throw<ArgumentOutOfRangeException>(() => stock.Release(amount, Now));
    }

    [Fact]
    public void Release_BeyondIntMaxValue_ThrowsInsteadOfWrappingNegative()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), int.MaxValue, Now);

        Should.Throw<OverflowException>(() => stock.Release(1, Now));
        stock.Quantity.ShouldBe(int.MaxValue);
    }
}
