using Catalog.Domain;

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
}
