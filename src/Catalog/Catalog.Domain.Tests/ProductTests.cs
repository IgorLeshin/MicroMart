using Catalog.Domain;

namespace Catalog.Domain.Tests;

public class ProductTests
{
    private static Money ValidPrice => Money.Create(9.99m, "EUR");

    [Fact]
    public void Create_WithValidData_AssignsGeneratedId()
    {
        var categoryId = Guid.CreateVersion7();

        var product = Product.Create("Mug", "A mug.", ValidPrice, "https://example.test/mug.png", categoryId);

        product.Id.ShouldNotBe(Guid.Empty);
        product.Name.ShouldBe("Mug");
        product.CategoryId.ShouldBe(categoryId);
    }

    [Fact]
    public void Create_AlwaysStartsVisible()
    {
        var product = Product.Create("Mug", "A mug.", ValidPrice, "https://example.test/mug.png", Guid.CreateVersion7());

        product.IsVisible.ShouldBeTrue();
    }

    [Fact]
    public void Hide_SetsIsVisibleToFalse()
    {
        var product = Product.Create("Mug", "A mug.", ValidPrice, "https://example.test/mug.png", Guid.CreateVersion7());

        product.Hide();

        product.IsVisible.ShouldBeFalse();
    }

    [Fact]
    public void Hide_WhenAlreadyHidden_StaysHidden()
    {
        var product = Product.Create("Mug", "A mug.", ValidPrice, "https://example.test/mug.png", Guid.CreateVersion7());
        product.Hide();

        product.Hide();

        product.IsVisible.ShouldBeFalse();
    }

    [Fact]
    public void Show_AfterHide_SetsIsVisibleToTrue()
    {
        var product = Product.Create("Mug", "A mug.", ValidPrice, "https://example.test/mug.png", Guid.CreateVersion7());
        product.Hide();

        product.Show();

        product.IsVisible.ShouldBeTrue();
    }

    [Fact]
    public void Show_WhenAlreadyVisible_StaysVisible()
    {
        var product = Product.Create("Mug", "A mug.", ValidPrice, "https://example.test/mug.png", Guid.CreateVersion7());

        product.Show();

        product.IsVisible.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankName_Throws(string name)
    {
        Should.Throw<ArgumentException>(() => Product.Create(name, "d", ValidPrice, "https://example.test/x.png", Guid.CreateVersion7()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankImageUrl_Throws(string imageUrl)
    {
        Should.Throw<ArgumentException>(() => Product.Create("Mug", "d", ValidPrice, imageUrl, Guid.CreateVersion7()));
    }

    [Fact]
    public void Create_WithEmptyCategoryId_Throws()
    {
        Should.Throw<ArgumentException>(() => Product.Create("Mug", "d", ValidPrice, "https://example.test/x.png", Guid.Empty));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankDescription_Throws(string? description)
    {
        Should.Throw<ArgumentException>(() => Product.Create("Mug", description!, ValidPrice, "https://example.test/x.png", Guid.CreateVersion7()));
    }
}
