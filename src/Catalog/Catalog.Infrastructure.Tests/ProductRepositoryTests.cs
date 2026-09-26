using Catalog.Domain;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Infrastructure.Tests;

public sealed class ProductRepositoryTests : PostgresIntegrationTestBase
{
    [Theory]
    [InlineData(1, "Mug A")]
    [InlineData(2, "Mug B")]
    public async Task ListAsync_FiltersByCategoryAndPaginates(int page, string expectedName)
    {
        await using var context = CreateContext();
        var mugs = Category.Create("Mugs");
        var books = Category.Create("Books");
        context.Categories.AddRange(mugs, books);
        context.Products.AddRange(
            Product.Create("Mug A", "d", Money.Create(5m, "EUR"), "https://example.test/a.png", mugs.Id),
            Product.Create("Mug B", "d", Money.Create(6m, "EUR"), "https://example.test/b.png", mugs.Id),
            Product.Create("Novel", "d", Money.Create(10m, "EUR"), "https://example.test/c.png", books.Id));
        await context.SaveChangesAsync();

        var repository = new ProductRepository(context);
        var result = await repository.ListAsync(page, pageSize: 1, categoryId: mugs.Id, CancellationToken.None);

        result.Total.ShouldBe(2);
        result.Items.Count.ShouldBe(1);
        result.Items[0].Name.ShouldBe(expectedName);
    }

    [Fact]
    public async Task GetByIdAsync_WithExistingId_ReturnsProduct()
    {
        var category = Category.Create("Mugs");
        var product = Product.Create("Mug", "A mug.", Money.Create(9.99m, "EUR"), "https://example.test/mug.png", category.Id);

        await using var context = CreateContext();
        context.Categories.Add(category);
        context.Products.Add(product);
        await context.SaveChangesAsync();

        var repository = new ProductRepository(context);
        var result = await repository.GetByIdAsync(product.Id, CancellationToken.None);

        result.ShouldNotBeNull();
        result.Name.ShouldBe("Mug");
    }

    [Fact]
    public async Task GetByIdAsync_WithUnknownId_ReturnsNull()
    {
        await using var context = CreateContext();
        var repository = new ProductRepository(context);

        var result = await repository.GetByIdAsync(Guid.CreateVersion7(), CancellationToken.None);

        result.ShouldBeNull();
    }

    [Fact]
    public async Task ListAsync_WithPageBelowOne_Throws()
    {
        await using var context = CreateContext();
        var repository = new ProductRepository(context);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => repository.ListAsync(0, 20, null, CancellationToken.None));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task ListAsync_WithPageSizeOutOfRange_Throws(int pageSize)
    {
        await using var context = CreateContext();
        var repository = new ProductRepository(context);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => repository.ListAsync(1, pageSize, null, CancellationToken.None));
    }

    [Fact]
    public async Task ListAsync_ExcludesHiddenProducts()
    {
        var category = Category.Create("Mugs");
        var visible = Product.Create("Visible Mug", "d", Money.Create(5m, "EUR"), "https://example.test/a.png", category.Id);
        var hidden = Product.Create("Hidden Mug", "d", Money.Create(6m, "EUR"), "https://example.test/b.png", category.Id);
        hidden.Hide();

        await using var context = CreateContext();
        context.Categories.Add(category);
        context.Products.AddRange(visible, hidden);
        await context.SaveChangesAsync();

        var repository = new ProductRepository(context);
        var result = await repository.ListAsync(1, 20, category.Id, CancellationToken.None);

        result.Items.ShouldHaveSingleItem();
        result.Items[0].Name.ShouldBe("Visible Mug");
    }

    [Fact]
    public async Task GetByIdAsync_WithHiddenProduct_StillReturnsIt()
    {
        var category = Category.Create("Mugs");
        var hidden = Product.Create("Hidden Mug", "d", Money.Create(6m, "EUR"), "https://example.test/b.png", category.Id);
        hidden.Hide();

        await using var context = CreateContext();
        context.Categories.Add(category);
        context.Products.Add(hidden);
        await context.SaveChangesAsync();

        var repository = new ProductRepository(context);
        var result = await repository.GetByIdAsync(hidden.Id, CancellationToken.None);

        result.ShouldNotBeNull();
        result.IsVisible.ShouldBeFalse();
    }

    [Fact]
    public async Task HideAsync_WithExistingProduct_PersistsAndReturnsTrue()
    {
        var category = Category.Create("Mugs");
        var product = Product.Create("Mug", "d", Money.Create(9.99m, "EUR"), "https://example.test/mug.png", category.Id);

        await using var context = CreateContext();
        context.Categories.Add(category);
        context.Products.Add(product);
        await context.SaveChangesAsync();

        var repository = new ProductRepository(context);
        var hidden = await repository.HideAsync(product.Id, CancellationToken.None);

        hidden.ShouldBeTrue();

        await using var verifyContext = CreateContext();
        var persisted = await verifyContext.Products.SingleAsync(p => p.Id == product.Id);
        persisted.IsVisible.ShouldBeFalse();
    }

    [Fact]
    public async Task ShowAsync_WithHiddenProduct_PersistsAndReturnsTrue()
    {
        var category = Category.Create("Mugs");
        var product = Product.Create("Mug", "d", Money.Create(9.99m, "EUR"), "https://example.test/mug.png", category.Id);
        product.Hide();

        await using var context = CreateContext();
        context.Categories.Add(category);
        context.Products.Add(product);
        await context.SaveChangesAsync();

        var repository = new ProductRepository(context);
        var shown = await repository.ShowAsync(product.Id, CancellationToken.None);

        shown.ShouldBeTrue();

        await using var verifyContext = CreateContext();
        var persisted = await verifyContext.Products.SingleAsync(p => p.Id == product.Id);
        persisted.IsVisible.ShouldBeTrue();
    }

    [Fact]
    public async Task HideAsync_WithUnknownId_ReturnsFalse()
    {
        await using var context = CreateContext();
        var repository = new ProductRepository(context);

        var result = await repository.HideAsync(Guid.CreateVersion7(), CancellationToken.None);

        result.ShouldBeFalse();
    }

    [Fact]
    public async Task AddAsync_PersistsProduct()
    {
        var category = Category.Create("Mugs");
        var product = Product.Create("Mug", "d", Money.Create(9.99m, "EUR"), "https://example.test/mug.png", category.Id);

        await using var context = CreateContext();
        context.Categories.Add(category);
        await context.SaveChangesAsync();

        var repository = new ProductRepository(context);
        await repository.AddAsync(product, CancellationToken.None);

        await using var verifyContext = CreateContext();
        var persisted = await verifyContext.Products.SingleAsync(p => p.Id == product.Id);
        persisted.Name.ShouldBe("Mug");
        persisted.IsVisible.ShouldBeTrue();
    }

    [Fact]
    public async Task UpdateAsync_WithExistingProduct_PersistsChangesAndReturnsIt()
    {
        var category = Category.Create("Mugs");
        var newCategory = Category.Create("Books");
        var product = Product.Create("Mug", "d", Money.Create(9.99m, "EUR"), "https://example.test/mug.png", category.Id);

        await using var context = CreateContext();
        context.Categories.AddRange(category, newCategory);
        context.Products.Add(product);
        await context.SaveChangesAsync();

        var repository = new ProductRepository(context);
        var result = await repository.UpdateAsync(
            product.Id, "Big Mug", "d2", Money.Create(19.99m, "USD"), "https://example.test/big-mug.png", newCategory.Id, CancellationToken.None);

        result.ShouldNotBeNull();
        result.Name.ShouldBe("Big Mug");

        await using var verifyContext = CreateContext();
        var persisted = await verifyContext.Products.SingleAsync(p => p.Id == product.Id);
        persisted.Name.ShouldBe("Big Mug");
        persisted.CategoryId.ShouldBe(newCategory.Id);
    }

    [Fact]
    public async Task UpdateAsync_WithUnknownId_ReturnsNull()
    {
        await using var context = CreateContext();
        var repository = new ProductRepository(context);

        var result = await repository.UpdateAsync(
            Guid.CreateVersion7(), "Mug", "d", Money.Create(9.99m, "EUR"), "https://example.test/mug.png", Guid.CreateVersion7(), CancellationToken.None);

        result.ShouldBeNull();
    }

    [Fact]
    public async Task GetByIdsAsync_ReturnsOnlyTheMatchingProductsIncludingHiddenOnes_AndIgnoresUnknownIds()
    {
        var category = Category.Create("Mugs");
        var visible = Product.Create("Mug", "d", Money.Create(5m, "EUR"), "https://example.test/a.png", category.Id);
        var hidden = Product.Create("Old Mug", "d", Money.Create(3m, "EUR"), "https://example.test/b.png", category.Id);
        hidden.Hide();

        await using var context = CreateContext();
        context.Categories.Add(category);
        context.Products.AddRange(visible, hidden);
        await context.SaveChangesAsync();

        var repository = new ProductRepository(context);
        var result = await repository.GetByIdsAsync([visible.Id, hidden.Id, Guid.CreateVersion7()], CancellationToken.None);

        result.Count.ShouldBe(2);
        result.ShouldContain(p => p.Id == visible.Id);
        // FR-BSK-05: hidden products still come back (with IsVisible=false),
        // unlike ListAsync's public listing - the caller needs to know it
        // exists but is no longer available, not have it silently vanish.
        result.ShouldContain(p => p.Id == hidden.Id && !p.IsVisible);
    }
}
