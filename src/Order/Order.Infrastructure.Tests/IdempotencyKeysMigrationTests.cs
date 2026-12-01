using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Order.Domain;

namespace Order.Infrastructure.Tests;

// ScopeIdempotencyKeysToUser: a key recorded before the migration must still
// be found by the user who placed the order, or its repeat would create a
// second order (FR-ORD-04).
public sealed class IdempotencyKeysMigrationTests : PostgresIntegrationTestBase
{
    private const string BeforeUserScope = "20261002175758_AddOrderSagas";

    private static readonly DateTimeOffset Now = new(2026, 10, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ExistingKeys_GetTheUserOfTheirOrder()
    {
        await MigrateToAsync(BeforeUserScope);
        var order = NewOrder();
        var key = Guid.CreateVersion7();
        await using (var context = CreateContext())
        {
            context.Orders.Add(order);
            await context.SaveChangesAsync();
            await context.Database.ExecuteSqlAsync(
                $"INSERT INTO order_idempotency_keys (idempotency_key, order_id, created_at) VALUES ({key}, {order.Id}, {Now})");
        }

        await MigrateToAsync(null);

        await using var verify = CreateContext();
        (await new IdempotencyStore(verify).FindOrderIdAsync(order.UserId, key, CancellationToken.None)).ShouldBe(order.Id);
    }

    // The known limit of the rollout (docs/02 "Backlog"): a replica of the
    // previous version can still write a key, but nobody finds it.
    [Fact]
    public async Task AKeyWrittenWithoutAUser_IsAccepted_ButBelongsToNobody()
    {
        var order = NewOrder();
        var key = Guid.CreateVersion7();
        await using var context = CreateContext();
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO order_idempotency_keys (idempotency_key, order_id, created_at) VALUES ({key}, {order.Id}, {Now})");

        (await new IdempotencyStore(context).FindOrderIdAsync(order.UserId, key, CancellationToken.None)).ShouldBeNull();
    }

    [Fact]
    public async Task Down_WithOneKeyUsedByTwoUsers_KeepsTheEarliestRow()
    {
        var key = Guid.CreateVersion7();
        var earlier = NewOrder();
        var later = NewOrder();
        await using (var context = CreateContext())
        {
            var repository = new OrderRepository(context);
            await repository.AddAsync(later, OrderSaga.Start(later.Id, Now).Saga, [], key, Now.AddMinutes(1), CancellationToken.None);
            await repository.AddAsync(earlier, OrderSaga.Start(earlier.Id, Now).Saga, [], key, Now, CancellationToken.None);
        }

        await MigrateToAsync(BeforeUserScope);

        await using var verify = CreateContext();
        (await verify.Database
            .SqlQuery<Guid>($"SELECT order_id AS \"Value\" FROM order_idempotency_keys WHERE idempotency_key = {key}")
            .ToListAsync()).ShouldBe([earlier.Id]);
    }

    private async Task MigrateToAsync(string? target)
    {
        await using var context = CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(target);
    }

    private static CustomerOrder NewOrder() =>
        CustomerOrder.Create(Guid.CreateVersion7(), [new OrderItem(Guid.CreateVersion7(), "Widget", 1, Money.Create(10m, "EUR"))], Now);
}
