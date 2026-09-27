namespace Basket.Domain.Tests;

public class BasketTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateEmpty_WithValidUserId_StartsWithNoItems()
    {
        var basket = CustomerBasket.CreateEmpty(Guid.CreateVersion7(), Now);

        basket.Items.ShouldBeEmpty();
        basket.UpdatedAt.ShouldBe(Now);
    }

    [Fact]
    public void CreateEmpty_WithEmptyUserId_Throws()
    {
        Should.Throw<ArgumentException>(() => CustomerBasket.CreateEmpty(Guid.Empty, Now));
    }

    [Fact]
    public void AddItem_WithNewProduct_AddsALine()
    {
        var basket = CustomerBasket.CreateEmpty(Guid.CreateVersion7(), Now);
        var productId = Guid.CreateVersion7();

        basket.AddItem(productId, 2, Now);

        basket.Items.ShouldHaveSingleItem();
        basket.Items.Single().ProductId.ShouldBe(productId);
        basket.Items.Single().Quantity.ShouldBe(2);
    }

    [Fact]
    public void AddItem_WithAlreadyPresentProduct_IncreasesQuantityInstadOfDuplicating()
    {
        var basket = CustomerBasket.CreateEmpty(Guid.CreateVersion7(), Now);
        var productId = Guid.CreateVersion7();
        basket.AddItem(productId, 2, Now);

        basket.AddItem(productId, 3, Now);

        basket.Items.ShouldHaveSingleItem();
        basket.Items.Single().Quantity.ShouldBe(5);
    }

    [Fact]
    public void AddItem_BumpsUpdatedAt()
    {
        var basket = CustomerBasket.CreateEmpty(Guid.CreateVersion7(), Now);
        var later = Now.AddMinutes(5);

        basket.AddItem(Guid.CreateVersion7(), 1, later);

        basket.UpdatedAt.ShouldBe(later);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    public void AddItem_WithQuantityOutOfRange_Throws(int quantity)
    {
        var basket = CustomerBasket.CreateEmpty(Guid.CreateVersion7(), Now);

        Should.Throw<ArgumentOutOfRangeException>(() => basket.AddItem(Guid.CreateVersion7(), quantity, Now));
    }

    [Fact]
    public void AddItem_WhenCombinedQuantityWouldExceedMax_Throws()
    {
        var basket = CustomerBasket.CreateEmpty(Guid.CreateVersion7(), Now);
        var productId = Guid.CreateVersion7();
        basket.AddItem(productId, 99, Now);

        Should.Throw<ArgumentOutOfRangeException>(() => basket.AddItem(productId, 2, Now));
    }

    [Fact]
    public void SetItemQuantity_WithExistingProduct_ReplacesQuantityAndReturnsTrue()
    {
        var basket = CustomerBasket.CreateEmpty(Guid.CreateVersion7(), Now);
        var productId = Guid.CreateVersion7();
        basket.AddItem(productId, 2, Now);

        var result = basket.SetItemQuantity(productId, 10, Now);

        result.ShouldBeTrue();
        basket.Items.Single().Quantity.ShouldBe(10);
    }

    [Fact]
    public void SetItemQuantity_WithUnknownProduct_ReturnsFalse()
    {
        var basket = CustomerBasket.CreateEmpty(Guid.CreateVersion7(), Now);

        var result = basket.SetItemQuantity(Guid.CreateVersion7(), 5, Now);

        result.ShouldBeFalse();
    }

    [Fact]
    public void RemoveItem_WithExistingProduct_RemovesItAndReturnsTrue()
    {
        var basket = CustomerBasket.CreateEmpty(Guid.CreateVersion7(), Now);
        var productId = Guid.CreateVersion7();
        basket.AddItem(productId, 2, Now);

        var result = basket.RemoveItem(productId, Now);

        result.ShouldBeTrue();
        basket.Items.ShouldBeEmpty();
    }

    [Fact]
    public void RemoveItem_WithUnknownProduct_ReturnsFalseAndDoesNotChangeUpdatedAt()
    {
        var basket = CustomerBasket.CreateEmpty(Guid.CreateVersion7(), Now);
        var later = Now.AddMinutes(5);

        var result = basket.RemoveItem(Guid.CreateVersion7(), later);

        result.ShouldBeFalse();
        basket.UpdatedAt.ShouldBe(Now);
    }

    [Fact]
    public void Clear_WithItems_RemovesThemAllAndBumpsUpdatedAt()
    {
        var basket = CustomerBasket.CreateEmpty(Guid.CreateVersion7(), Now);
        basket.AddItem(Guid.CreateVersion7(), 2, Now);
        var later = Now.AddMinutes(5);

        basket.Clear(later);

        basket.Items.ShouldBeEmpty();
        basket.UpdatedAt.ShouldBe(later);
    }

    [Fact]
    public void Clear_WithNoItems_DoesNotChangeUpdatedAt()
    {
        var basket = CustomerBasket.CreateEmpty(Guid.CreateVersion7(), Now);
        var later = Now.AddMinutes(5);

        basket.Clear(later);

        basket.UpdatedAt.ShouldBe(Now);
    }
}
