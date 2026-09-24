using Basket.Domain;

namespace Basket.Application.Tests;

public class AddBasketItemHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);

    private static TimeProvider FixedTimeProvider()
    {
        var timeProvider = Substitute.For<TimeProvider>();
        timeProvider.GetUtcNow().Returns(Now);
        return timeProvider;
    }

    [Fact]
    public async Task HandleAsync_WithNoExistingBasket_CreatesOneAndAddsTheItem()
    {
        var repository = Substitute.For<IBasketRepository>();
        var userId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();
        repository.GetTrackedByUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns((CustomerBasket?)null);
        repository.AddAsync(Arg.Any<CustomerBasket>(), Arg.Any<CancellationToken>()).Returns(true);

        var handler = new AddBasketItemHandler(repository, FixedTimeProvider());
        var result = await handler.HandleAsync(userId, new AddBasketItemCommand(productId, 2));

        result.ShouldNotBeNull();
        result.Items.ShouldHaveSingleItem();
        result.Items.Single().Quantity.ShouldBe(2);
        await repository.Received(1).AddAsync(result, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WithExistingBasket_AddsItemAndSaves()
    {
        var repository = Substitute.For<IBasketRepository>();
        var userId = Guid.CreateVersion7();
        var existing = CustomerBasket.CreateEmpty(userId, Now);
        repository.GetTrackedByUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns(existing);

        var handler = new AddBasketItemHandler(repository, FixedTimeProvider());
        var productId = Guid.CreateVersion7();
        var result = await handler.HandleAsync(userId, new AddBasketItemCommand(productId, 3));

        result.ShouldBe(existing);
        result!.Items.Single().Quantity.ShouldBe(3);
        await repository.Received(1).SaveAsync(existing, Arg.Any<CancellationToken>());
        await repository.DidNotReceive().AddAsync(Arg.Any<CustomerBasket>(), Arg.Any<CancellationToken>());
    }

    // code-reviewer HIGH finding: adding to an already-near-full line must
    // not throw - AddBasketItemCommandValidator only sees the incoming
    // quantity, not the basket's current state, so the handler itself has to
    // turn CustomerBasket.AddItem's ArgumentOutOfRangeException into a clean
    // "no" (null), not let it propagate as an unhandled exception.
    [Fact]
    public async Task HandleAsync_WhenCombinedQuantityWouldExceedMax_ReturnsNullWithoutSaving()
    {
        var repository = Substitute.For<IBasketRepository>();
        var userId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();
        var existing = CustomerBasket.CreateEmpty(userId, Now);
        existing.AddItem(productId, 99, Now);
        repository.GetTrackedByUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns(existing);

        var handler = new AddBasketItemHandler(repository, FixedTimeProvider());
        var result = await handler.HandleAsync(userId, new AddBasketItemCommand(productId, 2));

        result.ShouldBeNull();
        await repository.DidNotReceive().SaveAsync(Arg.Any<CustomerBasket>(), Arg.Any<CancellationToken>());
    }

    // security-reviewer LOW / code-reviewer MEDIUM finding: two
    // near-simultaneous first-touch requests can both see "no basket yet"
    // and both try to create one - the repository's AddAsync signals the
    // loser via `false` (unique-index conflict), and the handler must retry
    // against the winner's row instead of losing the item or crashing.
    [Fact]
    public async Task HandleAsync_WhenLosingTheCreateRace_RetriesAgainstTheWinnersBasket()
    {
        var repository = Substitute.For<IBasketRepository>();
        var userId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();
        var winnersBasket = CustomerBasket.CreateEmpty(userId, Now);
        repository.GetTrackedByUserIdAsync(userId, Arg.Any<CancellationToken>())
            .Returns((CustomerBasket?)null, winnersBasket);
        repository.AddAsync(Arg.Any<CustomerBasket>(), Arg.Any<CancellationToken>()).Returns(false);

        var handler = new AddBasketItemHandler(repository, FixedTimeProvider());
        var result = await handler.HandleAsync(userId, new AddBasketItemCommand(productId, 2));

        result.ShouldBe(winnersBasket);
        result!.Items.Single().Quantity.ShouldBe(2);
        await repository.Received(1).SaveAsync(winnersBasket, Arg.Any<CancellationToken>());
    }
}
