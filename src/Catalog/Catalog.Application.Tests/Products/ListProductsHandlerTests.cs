using Catalog.Application.Products;
using Catalog.Domain;

namespace Catalog.Application.Tests.Products;

public class ListProductsHandlerTests
{
    [Fact]
    public async Task HandleAsync_DelegatesQueryParametersToRepository()
    {
        var repository = Substitute.For<IProductRepository>();
        var categoryId = Guid.CreateVersion7();
        var expected = new ProductPage([], Page: 2, PageSize: 10, Total: 0);
        repository.ListAsync(2, 10, categoryId, Arg.Any<CancellationToken>()).Returns(expected);

        var handler = new ListProductsHandler(repository);
        var result = await handler.HandleAsync(new ListProductsQuery(Page: 2, PageSize: 10, CategoryId: categoryId));

        result.ShouldBe(expected);
    }
}
