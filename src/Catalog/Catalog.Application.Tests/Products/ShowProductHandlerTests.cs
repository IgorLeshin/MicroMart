using Catalog.Application.Products;

namespace Catalog.Application.Tests.Products;

public class ShowProductHandlerTests
{
    [Fact]
    public async Task HandleAsync_WithExistingId_ReturnsTrueFromRepository()
    {
        var repository = Substitute.For<IProductRepository>();
        var id = Guid.CreateVersion7();
        repository.ShowAsync(id, Arg.Any<CancellationToken>()).Returns(true);

        var handler = new ShowProductHandler(repository);
        var result = await handler.HandleAsync(id);

        result.ShouldBeTrue();
    }

    [Fact]
    public async Task HandleAsync_WithUnknownId_ReturnsFalse()
    {
        var repository = Substitute.For<IProductRepository>();
        var id = Guid.CreateVersion7();
        repository.ShowAsync(id, Arg.Any<CancellationToken>()).Returns(false);

        var handler = new ShowProductHandler(repository);
        var result = await handler.HandleAsync(id);

        result.ShouldBeFalse();
    }
}
