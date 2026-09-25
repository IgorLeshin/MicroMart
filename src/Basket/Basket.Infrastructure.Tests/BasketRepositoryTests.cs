using Basket.Domain;
using Microsoft.EntityFrameworkCore;

namespace Basket.Infrastructure.Tests;

public sealed class BasketRepositoryTests : PostgresIntegrationTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GetByUserIdAsync_WithUnknownUserId_ReturnsNull()
    {
        await using var context = CreateContext();
        var repository = new BasketRepository(context);

        var result = await repository.GetByUserIdAsync(Guid.CreateVersion7(), CancellationToken.None);

        result.ShouldBeNull();
    }

    [Fact]
    public async Task AddAsync_PersistsBasketWithItems()
    {
        var userId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();
        var basket = CustomerBasket.CreateEmpty(userId, Now);
        basket.AddItem(productId, 3, Now);

        await using var context = CreateContext();
        var repository = new BasketRepository(context);
        await repository.AddAsync(basket, CancellationToken.None);

        await using var verifyContext = CreateContext();
        var persisted = await verifyContext.Baskets.SingleAsync(b => b.UserId == userId);
        persisted.Items.ShouldHaveSingleItem();
        persisted.Items.Single().ProductId.ShouldBe(productId);
        persisted.Items.Single().Quantity.ShouldBe(3);
    }

    [Fact]
    public async Task GetByUserIdAsync_WithExistingBasket_ReturnsItWithItems()
    {
        var userId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();
        var basket = CustomerBasket.CreateEmpty(userId, Now);
        basket.AddItem(productId, 2, Now);

        await using var context = CreateContext();
        context.Baskets.Add(basket);
        await context.SaveChangesAsync();

        var repository = new BasketRepository(context);
        var result = await repository.GetByUserIdAsync(userId, CancellationToken.None);

        result.ShouldNotBeNull();
        result.Items.Single().ProductId.ShouldBe(productId);
    }

    [Fact]
    public async Task SaveAsync_PersistsMutationsToAnAlreadyTrackedBasket()
    {
        var userId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();
        var basket = CustomerBasket.CreateEmpty(userId, Now);

        await using var context = CreateContext();
        context.Baskets.Add(basket);
        await context.SaveChangesAsync();

        var repository = new BasketRepository(context);
        var loaded = await repository.GetByUserIdAsync(userId, CancellationToken.None);
        loaded!.AddItem(productId, 5, Now);
        await repository.SaveAsync(loaded, CancellationToken.None);

        await using var verifyContext = CreateContext();
        var persisted = await verifyContext.Baskets.SingleAsync(b => b.UserId == userId);
        persisted.Items.Single().Quantity.ShouldBe(5);
    }

    [Fact]
    public async Task AddAsync_WithSecondBasketForSameUser_ReturnsFalseInsteadOfThrowing()
    {
        var userId = Guid.CreateVersion7();

        await using var context = CreateContext();
        var repository = new BasketRepository(context);
        await repository.AddAsync(CustomerBasket.CreateEmpty(userId, Now), CancellationToken.None);

        await using var secondContext = CreateContext();
        var secondRepository = new BasketRepository(secondContext);
        var result = await secondRepository.AddAsync(CustomerBasket.CreateEmpty(userId, Now), CancellationToken.None);

        result.ShouldBeFalse();
    }

    // Regression guard for the fix itself, not just its outward signal: a
    // failed insert must not leave the losing basket stuck tracked in Added
    // state, or the very next SaveChangesAsync on the same context (the
    // caller's fallback GetByUserIdAsync + SaveAsync) would hit the same
    // unique-constraint violation all over again.
    [Fact]
    public async Task AddAsync_AfterLosingTheRace_LeavesTheContextUsableForARetry()
    {
        var userId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();

        await using var winnerContext = CreateContext();
        var winnerRepository = new BasketRepository(winnerContext);
        await winnerRepository.AddAsync(CustomerBasket.CreateEmpty(userId, Now), CancellationToken.None);

        await using var loserContext = CreateContext();
        var loserRepository = new BasketRepository(loserContext);
        var addResult = await loserRepository.AddAsync(CustomerBasket.CreateEmpty(userId, Now), CancellationToken.None);
        addResult.ShouldBeFalse();

        var winnersBasket = await loserRepository.GetByUserIdAsync(userId, CancellationToken.None);
        winnersBasket!.AddItem(productId, 1, Now);
        await loserRepository.SaveAsync(winnersBasket, CancellationToken.None);

        await using var verifyContext = CreateContext();
        var persisted = await verifyContext.Baskets.SingleAsync(b => b.UserId == userId);
        persisted.Items.Single().ProductId.ShouldBe(productId);
    }

    [Fact]
    public async Task DeleteStaleAsync_DeletesOnlyBasketsUpdatedBeforeTheCutoff_IncludingTheirItems()
    {
        var staleUserId = Guid.CreateVersion7();
        var freshUserId = Guid.CreateVersion7();
        var cutoff = Now;
        var staleBasket = CustomerBasket.CreateEmpty(staleUserId, cutoff.AddDays(-1));
        staleBasket.AddItem(Guid.CreateVersion7(), 1, cutoff.AddDays(-1));
        var freshBasket = CustomerBasket.CreateEmpty(freshUserId, cutoff.AddSeconds(1));

        await using var context = CreateContext();
        context.Baskets.AddRange(staleBasket, freshBasket);
        await context.SaveChangesAsync();

        var repository = new BasketRepository(context);
        var deletedCount = await repository.DeleteStaleAsync(cutoff, CancellationToken.None);

        deletedCount.ShouldBe(1);
        await using var verifyContext = CreateContext();
        (await verifyContext.Baskets.AnyAsync(b => b.UserId == staleUserId)).ShouldBeFalse();
        (await verifyContext.Baskets.AnyAsync(b => b.UserId == freshUserId)).ShouldBeTrue();
        // Owned-table cascade (basket_items) - not just the parent row.
        (await verifyContext.Database.SqlQuery<int>($"SELECT COUNT(*)::int AS \"Value\" FROM basket_items").SingleAsync())
            .ShouldBe(0);
    }

    [Fact]
    public async Task DeleteStaleAsync_WithNoStaleBaskets_ReturnsZero()
    {
        var basket = CustomerBasket.CreateEmpty(Guid.CreateVersion7(), Now);

        await using var context = CreateContext();
        context.Baskets.Add(basket);
        await context.SaveChangesAsync();

        var repository = new BasketRepository(context);
        var deletedCount = await repository.DeleteStaleAsync(Now.AddDays(-90), CancellationToken.None);

        deletedCount.ShouldBe(0);
    }
}
