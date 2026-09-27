namespace Inventory.Application.Tests;

public class ApplyOrderCreatedHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 27, 12, 0, 0, TimeSpan.Zero);

    private static TimeProvider FixedTimeProvider()
    {
        var timeProvider = Substitute.For<TimeProvider>();
        timeProvider.GetUtcNow().Returns(Now);
        return timeProvider;
    }

    [Fact]
    public async Task HandleAsync_DelegatesToRepositoryWithItemsAndCurrentTime()
    {
        var repository = Substitute.For<IStockRepository>();
        var eventId = Guid.CreateVersion7();
        var items = new List<OrderCreatedItem> { new(Guid.CreateVersion7(), 2) };
        var expected = new ApplyOrderCreatedResult(WasDuplicate: false, Items: [new OrderCreatedItemResult(items[0].ProductId, StockDecreaseOutcome.Applied)]);
        repository.ApplyOrderCreatedAsync(eventId, items, Now, Arg.Any<CancellationToken>()).Returns(expected);

        var handler = new ApplyOrderCreatedHandler(repository, FixedTimeProvider());
        var result = await handler.HandleAsync(new ApplyOrderCreatedCommand(eventId, Guid.CreateVersion7(), items));

        result.ShouldBe(expected);
        await repository.Received(1).ApplyOrderCreatedAsync(eventId, items, Now, Arg.Any<CancellationToken>());
    }
}
