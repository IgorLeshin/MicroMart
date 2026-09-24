using Basket.Domain;

namespace Basket.Application.Tests;

public class SetBasketItemQuantityHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);

    private static TimeProvider FixedTimeProvider()
    {
        var timeProvider = Substitute.For<TimeProvider>();
        timeProvider.GetUtcNow().Returns(Now);
        return timeProvider;
    }

    [Fact]
    public async Task HandleAsync_WithNoExistingBasket_ReturnsNull()
    {
        var repository = Substitute.For<IBasketRepository>();
        var userId = Guid.CreateVersion7();
        repository.GetTrackedByUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns((CustomerBasket?)null);

        var handler = new SetBasketItemQuantityHandler(repository, FixedTimeProvider());
        var result = await handler.HandleAsync(userId, Guid.CreateVersion7(), new SetBasketItemQuantityCommand(5));

        result.ShouldBeNull();
    }

    [Fact]
    public async Task HandleAsync_WithProductNotInBasket_ReturnsNullWithoutSaving()
    {
        var repository = Substitute.For<IBasketRepository>();
        var userId = Guid.CreateVersion7();
        var existing = CustomerBasket.CreateEmpty(userId, Now);
        repository.GetTrackedByUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns(existing);

        var handler = new SetBasketItemQuantityHandler(repository, FixedTimeProvider());
        var result = await handler.HandleAsync(userId, Guid.CreateVersion7(), new SetBasketItemQuantityCommand(5));

        result.ShouldBeNull();
        await repository.DidNotReceive().SaveAsync(Arg.Any<CustomerBasket>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WithExistingItem_UpdatesQuantityAndSaves()
    {
        var repository = Substitute.For<IBasketRepository>();
        var userId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();
        var existing = CustomerBasket.CreateEmpty(userId, Now);
        existing.AddItem(productId, 1, Now);
        repository.GetTrackedByUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns(existing);

        var handler = new SetBasketItemQuantityHandler(repository, FixedTimeProvider());
        var result = await handler.HandleAsync(userId, productId, new SetBasketItemQuantityCommand(7));

        result.ShouldBe(existing);
        result!.Items.Single().Quantity.ShouldBe(7);
        await repository.Received(1).SaveAsync(existing, Arg.Any<CancellationToken>());
    }
}
