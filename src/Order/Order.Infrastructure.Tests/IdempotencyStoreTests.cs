using Order.Domain;

namespace Order.Infrastructure.Tests;

public sealed class IdempotencyStoreTests : PostgresIntegrationTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 9, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task FindOrderIdAsync_WithUnknownKey_ReturnsNull()
    {
        (await FindAsync(Guid.CreateVersion7(), Guid.CreateVersion7())).ShouldBeNull();
    }

    [Fact]
    public async Task FindOrderIdAsync_ReturnsTheOrderSavedUnderTheKey()
    {
        var key = Guid.CreateVersion7();
        var order = await AddOrderAsync(Guid.CreateVersion7(), key);

        (await FindAsync(order.UserId, key)).ShouldBe(order.Id);
    }

    [Fact]
    public async Task FindOrderIdAsync_WithAnotherUsersKey_ReturnsNull()
    {
        var key = Guid.CreateVersion7();
        await AddOrderAsync(Guid.CreateVersion7(), key);

        (await FindAsync(Guid.CreateVersion7(), key)).ShouldBeNull();
    }

    [Fact]
    public async Task TheSameKeyOfTwoUsers_PointsAtEachUsersOwnOrder()
    {
        var key = Guid.CreateVersion7();
        var first = await AddOrderAsync(Guid.CreateVersion7(), key);
        var second = await AddOrderAsync(Guid.CreateVersion7(), key);

        (await FindAsync(first.UserId, key)).ShouldBe(first.Id);
        (await FindAsync(second.UserId, key)).ShouldBe(second.Id);
    }

    private async Task<Guid?> FindAsync(Guid userId, Guid key)
    {
        await using var context = CreateContext();
        return await new IdempotencyStore(context).FindOrderIdAsync(userId, key, CancellationToken.None);
    }

    private async Task<CustomerOrder> AddOrderAsync(Guid userId, Guid key)
    {
        var order = CustomerOrder.Create(userId, [new OrderItem(Guid.CreateVersion7(), "Widget", 1, Money.Create(10m, "EUR"))], Now);
        await using var context = CreateContext();
        (await new OrderRepository(context).AddAsync(
            order, OrderSaga.Start(order.Id, Now).Saga, [], key, Now, CancellationToken.None)).ShouldBeTrue();
        return order;
    }
}
