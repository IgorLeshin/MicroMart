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
    public void Decrease_WithSufficientStock_ReducesQuantityAndReportsNoShortage()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 10, Now);
        var later = Now.AddHours(1);

        var isShortage = stock.Decrease(4, later);

        isShortage.ShouldBeFalse();
        stock.Quantity.ShouldBe(6);
        stock.UpdatedAt.ShouldBe(later);
    }

    // FR-INV-04: shortage is only logged (by the Application layer, using this
    // return value) - it never blocks and quantity never goes negative, since
    // the API's own Stock.quantity schema has `minimum: 0`.
    [Fact]
    public void Decrease_BeyondAvailableStock_ClampsToZeroAndReportsShortage()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 3, Now);

        var isShortage = stock.Decrease(5, Now);

        isShortage.ShouldBeTrue();
        stock.Quantity.ShouldBe(0);
    }

    [Fact]
    public void Decrease_ExactlyAvailableStock_ReachesZeroWithoutShortage()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 5, Now);

        var isShortage = stock.Decrease(5, Now);

        isShortage.ShouldBeFalse();
        stock.Quantity.ShouldBe(0);
    }

    [Fact]
    public void Decrease_WithNegativeAmount_Throws()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 5, Now);

        Should.Throw<ArgumentOutOfRangeException>(() => stock.Decrease(-1, Now));
    }
}
