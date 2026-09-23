using Catalog.Application.Products;

namespace Catalog.Application.Tests.Products;

public class HideProductHandlerTests
{
    [Fact]
    public async Task HandleAsync_WithExistingId_ReturnsTrueFromRepository()
    {
        var repository = Substitute.For<IProductRepository>();
        var id = Guid.CreateVersion7();
        repository.HideAsync(id, Arg.Any<CancellationToken>()).Returns(true);

        var handler = new HideProductHandler(repository);
        var result = await handler.HandleAsync(id);

        result.ShouldBeTrue();
    }

    [Fact]
    public async Task HandleAsync_WithUnknownId_ReturnsFalse()
    {
        var repository = Substitute.For<IProductRepository>();
        var id = Guid.CreateVersion7();
        repository.HideAsync(id, Arg.Any<CancellationToken>()).Returns(false);

        var handler = new HideProductHandler(repository);
        var result = await handler.HandleAsync(id);

        result.ShouldBeFalse();
    }
}
