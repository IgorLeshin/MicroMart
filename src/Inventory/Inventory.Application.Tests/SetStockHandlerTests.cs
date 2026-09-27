using Inventory.Domain;

namespace Inventory.Application.Tests;

public class SetStockHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 27, 12, 0, 0, TimeSpan.Zero);

    private static TimeProvider FixedTimeProvider()
    {
        var timeProvider = Substitute.For<TimeProvider>();
        timeProvider.GetUtcNow().Returns(Now);
        return timeProvider;
    }

    [Fact]
    public async Task HandleAsync_DelegatesToRepositoryWithQuantityAndCurrentTime()
    {
        var repository = Substitute.For<IStockRepository>();
        var productId = Guid.CreateVersion7();
        var stock = Stock.Create(productId, 10, Now);
        repository.SetAsync(productId, 10, Now, Arg.Any<CancellationToken>()).Returns(stock);

        var handler = new SetStockHandler(repository, FixedTimeProvider());
        var result = await handler.HandleAsync(productId, new SetStockCommand(10));

        result.ShouldBe(stock);
        await repository.Received(1).SetAsync(productId, 10, Now, Arg.Any<CancellationToken>());
    }
}
