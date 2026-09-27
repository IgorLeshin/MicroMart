using Inventory.Domain;

namespace Inventory.Application.Tests;

public class GetStockHandlerTests
{
    [Fact]
    public async Task HandleAsync_WithExistingProductId_ReturnsStockFromRepository()
    {
        var repository = Substitute.For<IStockRepository>();
        var productId = Guid.CreateVersion7();
        var stock = Stock.Create(productId, 5, DateTimeOffset.UtcNow);
        repository.GetByProductIdAsync(productId, Arg.Any<CancellationToken>()).Returns(stock);

        var handler = new GetStockHandler(repository);
        var result = await handler.HandleAsync(productId);

        result.ShouldBe(stock);
    }

    [Fact]
    public async Task HandleAsync_WithUnknownProductId_ReturnsNull()
    {
        var repository = Substitute.For<IStockRepository>();
        var productId = Guid.CreateVersion7();
        repository.GetByProductIdAsync(productId, Arg.Any<CancellationToken>()).Returns((Stock?)null);

        var handler = new GetStockHandler(repository);
        var result = await handler.HandleAsync(productId);

        result.ShouldBeNull();
    }
}
