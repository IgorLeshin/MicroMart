using Catalog.Application.Categories;
using Catalog.Domain;

namespace Catalog.Application.Tests.Categories;

public class ListCategoriesHandlerTests
{
    [Fact]
    public async Task HandleAsync_ReturnsCategoriesFromRepository()
    {
        var repository = Substitute.For<ICategoryRepository>();
        IReadOnlyList<Category> categories = [Category.Create("Mugs"), Category.Create("Books")];
        repository.ListAllAsync(Arg.Any<CancellationToken>()).Returns(categories);

        var handler = new ListCategoriesHandler(repository);
        var result = await handler.HandleAsync();

        result.ShouldBe(categories);
    }
}
