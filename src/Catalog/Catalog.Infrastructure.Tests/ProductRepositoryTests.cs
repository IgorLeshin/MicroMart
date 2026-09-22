using Catalog.Domain;

namespace Catalog.Infrastructure.Tests;

public sealed class ProductRepositoryTests : PostgresIntegrationTestBase
{
    [Fact]
    public async Task ListAsync_FiltersByCategoryAndPaginates()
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
        var page = await repository.ListAsync(page: 1, pageSize: 1, categoryId: mugs.Id, CancellationToken.None);

        page.Total.ShouldBe(2);
        page.Items.Count.ShouldBe(1);
        page.Items[0].Name.ShouldBe("Mug A");
    }

    [Fact]
    public async Task GetByIdAsync_WithUnknownId_ReturnsNull()
    {
        await using var context = CreateContext();
        var repository = new ProductRepository(context);

        var result = await repository.GetByIdAsync(Guid.CreateVersion7(), CancellationToken.None);

        result.ShouldBeNull();
    }
}
