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
}
