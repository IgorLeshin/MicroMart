using Inventory.Domain;

namespace Inventory.Application.Tests;

public class ListStockHandlerTests
{
    [Fact]
    public async Task HandleAsync_ReturnsWhatTheRepositoryFinds()
    {
        var repository = Substitute.For<IStockRepository>();
        var known = Guid.CreateVersion7();
        var unknown = Guid.CreateVersion7();
        var stock = Stock.Create(known, 5, DateTimeOffset.UtcNow);
        repository.GetByProductIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([stock]);

        var handler = new ListStockHandler(repository);
        var result = await handler.HandleAsync([known, unknown]);

        result.ShouldBe([stock]);
    }

    // inventory.openapi.yaml: repeated ids count once - the repository is
    // asked for each product a single time.
    [Fact]
    public async Task HandleAsync_WithRepeatedIds_AsksForEachProductOnce()
    {
        var repository = Substitute.For<IStockRepository>();
        repository.GetByProductIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([]);
        var productId = Guid.CreateVersion7();

        var handler = new ListStockHandler(repository);
        await handler.HandleAsync([productId, productId]);

        await repository.Received(1).GetByProductIdsAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(productId)),
            Arg.Any<CancellationToken>());
    }
}
