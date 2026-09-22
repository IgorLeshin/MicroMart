using Catalog.Application.Products;
using Catalog.Domain;

namespace Catalog.Application.Tests.Products;

public class GetProductByIdHandlerTests
{
    [Fact]
    public async Task HandleAsync_WithExistingId_ReturnsProductFromRepository()
    {
        var repository = Substitute.For<IProductRepository>();
        var product = Product.Create("Mug", "A mug.", Money.Create(9.99m, "EUR"), "https://example.test/mug.png", Guid.CreateVersion7());
        repository.GetByIdAsync(product.Id, Arg.Any<CancellationToken>()).Returns(product);

        var handler = new GetProductByIdHandler(repository);
        var result = await handler.HandleAsync(product.Id);

        result.ShouldBe(product);
    }

    [Fact]
    public async Task HandleAsync_WithUnknownId_ReturnsNull()
    {
        var repository = Substitute.For<IProductRepository>();
        var id = Guid.CreateVersion7();
        repository.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns((Product?)null);

        var handler = new GetProductByIdHandler(repository);
        var result = await handler.HandleAsync(id);

        result.ShouldBeNull();
    }
}
