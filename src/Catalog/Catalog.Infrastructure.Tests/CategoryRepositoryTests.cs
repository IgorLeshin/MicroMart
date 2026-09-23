using Catalog.Domain;

namespace Catalog.Infrastructure.Tests;

public sealed class CategoryRepositoryTests : PostgresIntegrationTestBase
{
    [Fact]
    public async Task ListAllAsync_ReturnsCategoriesOrderedByName()
    {
        await using var context = CreateContext();
        context.Categories.AddRange(Category.Create("Mugs"), Category.Create("Books"));
        await context.SaveChangesAsync();

        var repository = new CategoryRepository(context);
        var result = await repository.ListAllAsync(CancellationToken.None);

        result.Select(c => c.Name).ShouldBe(["Books", "Mugs"]);
    }

    [Fact]
    public async Task ExistsAsync_WithExistingId_ReturnsTrue()
    {
        var category = Category.Create("Mugs");
        await using var context = CreateContext();
        context.Categories.Add(category);
        await context.SaveChangesAsync();

        var repository = new CategoryRepository(context);
        var result = await repository.ExistsAsync(category.Id, CancellationToken.None);

        result.ShouldBeTrue();
    }

    [Fact]
    public async Task ExistsAsync_WithUnknownId_ReturnsFalse()
    {
        await using var context = CreateContext();
        var repository = new CategoryRepository(context);

        var result = await repository.ExistsAsync(Guid.CreateVersion7(), CancellationToken.None);

        result.ShouldBeFalse();
    }
}
