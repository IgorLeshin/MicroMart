using Catalog.Application.Products;
using Catalog.Domain;

namespace Catalog.Application.Tests.Products;

public class BatchGetProductsHandlerTests
{
    [Fact]
    public async Task HandleAsync_DelegatesToRepositoryWithTheRequestedIds()
    {
        var repository = Substitute.For<IProductRepository>();
        var product = Product.Create("Mug", "A mug.", Money.Create(9.99m, "EUR"), "https://example.test/mug.png", Guid.CreateVersion7());
        var ids = new[] { product.Id };
        repository.GetByIdsAsync(ids, Arg.Any<CancellationToken>()).Returns([product]);

        var handler = new BatchGetProductsHandler(repository);
        var result = await handler.HandleAsync(new BatchGetProductsQuery(ids));

        result.ShouldHaveSingleItem();
        result[0].ShouldBe(product);
    }
}
