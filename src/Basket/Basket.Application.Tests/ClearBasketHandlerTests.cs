using Basket.Domain;

namespace Basket.Application.Tests;

public class ClearBasketHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 26, 12, 0, 0, TimeSpan.Zero);

    private static TimeProvider FixedTimeProvider()
    {
        var timeProvider = Substitute.For<TimeProvider>();
        timeProvider.GetUtcNow().Returns(Now);
        return timeProvider;
    }

    [Fact]
    public async Task HandleAsync_WithNoExistingBasket_DoesNothing()
    {
        var repository = Substitute.For<IBasketRepository>();
        var userId = Guid.CreateVersion7();
        repository.GetTrackedByUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns((CustomerBasket?)null);

        var handler = new ClearBasketHandler(repository, FixedTimeProvider());
        await handler.HandleAsync(userId);

        await repository.DidNotReceive().SaveAsync(Arg.Any<CustomerBasket>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WithItems_ClearsAndSaves()
    {
        var repository = Substitute.For<IBasketRepository>();
        var userId = Guid.CreateVersion7();
        var existing = CustomerBasket.CreateEmpty(userId, Now);
        existing.AddItem(Guid.CreateVersion7(), 2, Now);
        repository.GetTrackedByUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns(existing);

        var handler = new ClearBasketHandler(repository, FixedTimeProvider());
        await handler.HandleAsync(userId);

        existing.Items.ShouldBeEmpty();
        await repository.Received(1).SaveAsync(existing, Arg.Any<CancellationToken>());
    }
}
