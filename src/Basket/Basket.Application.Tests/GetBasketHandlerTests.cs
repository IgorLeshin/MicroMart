using Basket.Domain;

namespace Basket.Application.Tests;

public class GetBasketHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);

    private static TimeProvider FixedTimeProvider()
    {
        var timeProvider = Substitute.For<TimeProvider>();
        timeProvider.GetUtcNow().Returns(Now);
        return timeProvider;
    }

    [Fact]
    public async Task HandleAsync_WithExistingBasket_ReturnsItWithoutCreatingANewOne()
    {
        var repository = Substitute.For<IBasketRepository>();
        var userId = Guid.CreateVersion7();
        var existing = CustomerBasket.CreateEmpty(userId, Now);
        repository.GetByUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns(existing);

        var handler = new GetBasketHandler(repository, FixedTimeProvider());
        var result = await handler.HandleAsync(userId);

        result.ShouldBe(existing);
        await repository.DidNotReceive().AddAsync(Arg.Any<CustomerBasket>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WithNoExistingBasket_CreatesAndPersistsAnEmptyOne()
    {
        var repository = Substitute.For<IBasketRepository>();
        var userId = Guid.CreateVersion7();
        repository.GetByUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns((CustomerBasket?)null);
        repository.AddAsync(Arg.Any<CustomerBasket>(), Arg.Any<CancellationToken>()).Returns(true);

        var handler = new GetBasketHandler(repository, FixedTimeProvider());
        var result = await handler.HandleAsync(userId);

        result.UserId.ShouldBe(userId);
        result.Items.ShouldBeEmpty();
        await repository.Received(1).AddAsync(result, Arg.Any<CancellationToken>());
    }

    // security-reviewer LOW / code-reviewer MEDIUM finding: a first-time
    // user's GET /basket (page load) can race another first-touch request
    // for the same user - AddAsync signals the loser via `false`, and the
    // handler must re-read the winner's row instead of crashing.
    [Fact]
    public async Task HandleAsync_WhenLosingTheCreateRace_ReturnsTheWinnersBasket()
    {
        var repository = Substitute.For<IBasketRepository>();
        var userId = Guid.CreateVersion7();
        var winnersBasket = CustomerBasket.CreateEmpty(userId, Now);
        repository.GetByUserIdAsync(userId, Arg.Any<CancellationToken>())
            .Returns((CustomerBasket?)null, winnersBasket);
        repository.AddAsync(Arg.Any<CustomerBasket>(), Arg.Any<CancellationToken>()).Returns(false);

        var handler = new GetBasketHandler(repository, FixedTimeProvider());
        var result = await handler.HandleAsync(userId);

        result.ShouldBe(winnersBasket);
    }
}
