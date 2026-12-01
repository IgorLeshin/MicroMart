using Order.Application;
using Order.Domain;
using Microsoft.EntityFrameworkCore;

namespace Order.Infrastructure.Tests;

public sealed class OrderRepositoryTests : PostgresIntegrationTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 9, 26, 12, 0, 0, TimeSpan.Zero);

    private static OrderItem MakeItem() =>
        new(Guid.CreateVersion7(), "Widget", 2, Money.Create(10m, "EUR"));

    [Fact]
    public async Task AddAsync_PersistsOrderWithItemsAndTotal()
    {
        var userId = Guid.CreateVersion7();
        var order = CustomerOrder.Create(userId, [MakeItem()], Now);

        await using var context = CreateContext();
        var repository = new OrderRepository(context);
        await repository.AddAsync(order, OrderSaga.Start(order.Id, Now).Saga, [MakePendingEvent(order.Id)], Guid.CreateVersion7(), Now, CancellationToken.None);

        await using var verifyContext = CreateContext();
        var persisted = await verifyContext.Orders.SingleAsync(o => o.UserId == userId);
        persisted.Items.ShouldHaveSingleItem();
        persisted.TotalAmount.Amount.ShouldBe(20m);
        persisted.Status.ShouldBe(OrderStatus.Created);
    }

    [Fact]
    public async Task AddAsync_WritesTheOutboxMessageInTheSameTransaction()
    {
        var order = CustomerOrder.Create(Guid.CreateVersion7(), [MakeItem()], Now);
        var pendingEvent = new PendingEvent(Guid.CreateVersion7(), "reserve-stock", order.Id.ToString(), """{"eventId":"test"}""");

        await using var context = CreateContext();
        var repository = new OrderRepository(context);
        await repository.AddAsync(order, OrderSaga.Start(order.Id, Now).Saga, [pendingEvent], Guid.CreateVersion7(), Now, CancellationToken.None);

        await using var verifyContext = CreateContext();
        // No aliases needed: this context has UseSnakeCaseNamingConvention(),
        // which SqlQuery<T> also applies to OutboxRow's property names when
        // generating its own wrapper query (Type -> type, ProcessedAt ->
        // processed_at) - an alias here just fights that translation instead
        // of matching it, and 42703s.
        var row = await verifyContext.Database
            .SqlQuery<OutboxRow>($"SELECT type, key, payload, processed_at FROM outbox_messages WHERE id = {pendingEvent.Id}")
            .SingleAsync();
        row.Type.ShouldBe("reserve-stock");
        row.Key.ShouldBe(order.Id.ToString());
        row.Payload.ShouldBe("""{"eventId":"test"}""");
        row.ProcessedAt.ShouldBeNull();
    }

    // Proves the atomicity NFR-ARC-03 actually depends on: a second, otherwise
    // perfectly valid order fails to persist because its outbox row collides
    // (same id) with one already written - and since both inserts are one
    // SaveChangesAsync call, the order insert is rolled back too, not left
    // half-committed.
    [Fact]
    public async Task AddAsync_WhenTheOutboxInsertFails_RollsBackTheOrderToo()
    {
        var sharedOutboxId = Guid.CreateVersion7();
        var firstOrder = CustomerOrder.Create(Guid.CreateVersion7(), [MakeItem()], Now);

        await using var context = CreateContext();
        var repository = new OrderRepository(context);
        await repository.AddAsync(firstOrder, OrderSaga.Start(firstOrder.Id, Now).Saga, [MakePendingEvent(firstOrder.Id, sharedOutboxId)], Guid.CreateVersion7(), Now, CancellationToken.None);

        var secondOrder = CustomerOrder.Create(Guid.CreateVersion7(), [MakeItem()], Now);
        await using var secondContext = CreateContext();
        var secondRepository = new OrderRepository(secondContext);

        await Should.ThrowAsync<DbUpdateException>(() =>
            secondRepository.AddAsync(secondOrder, OrderSaga.Start(secondOrder.Id, Now).Saga, [MakePendingEvent(secondOrder.Id, sharedOutboxId)], Guid.CreateVersion7(), Now, CancellationToken.None));

        await using var verifyContext = CreateContext();
        (await verifyContext.Orders.AnyAsync(o => o.Id == secondOrder.Id)).ShouldBeFalse();
    }

    // FR-ORD-04: the loser of a race on one key leaves nothing behind, and
    // the same repository can still be used afterwards.
    [Fact]
    public async Task AddAsync_WhenTheUsersKeyIsTaken_ReturnsFalseAndPersistsNothing()
    {
        var userId = Guid.CreateVersion7();
        var key = Guid.CreateVersion7();
        var winner = CustomerOrder.Create(userId, [MakeItem()], Now);
        var loser = CustomerOrder.Create(userId, [MakeItem()], Now);
        var loserCommand = MakePendingEvent(loser.Id);
        await using (var context = CreateContext())
        {
            (await new OrderRepository(context).AddAsync(
                winner, OrderSaga.Start(winner.Id, Now).Saga, [MakePendingEvent(winner.Id)], key, Now, CancellationToken.None)).ShouldBeTrue();
        }

        await using var loserContext = CreateContext();
        var added = await new OrderRepository(loserContext).AddAsync(
            loser, OrderSaga.Start(loser.Id, Now).Saga, [loserCommand], key, Now, CancellationToken.None);

        added.ShouldBeFalse();
        loserContext.ChangeTracker.Entries().ShouldBeEmpty();
        await using var verifyContext = CreateContext();
        (await verifyContext.Orders.Select(o => o.Id).ToListAsync()).ShouldBe([winner.Id]);
        (await verifyContext.Sagas.Select(s => s.OrderId).ToListAsync()).ShouldBe([winner.Id]);
        (await verifyContext.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM outbox_messages WHERE id = {loserCommand.Id}")
            .ToListAsync()).ShouldBeEmpty();
    }

    private static PendingEvent MakePendingEvent(Guid orderId, Guid? id = null) =>
        new(id ?? Guid.CreateVersion7(), "reserve-stock", orderId.ToString(), "{}");

    private sealed record OutboxRow(string Type, string Key, string Payload, DateTimeOffset? ProcessedAt);

    [Fact]
    public async Task ListAsync_ForAUser_ReturnsOnlyTheirOrders_NewestFirst()
    {
        var userId = Guid.CreateVersion7();
        var older = CustomerOrder.Create(userId, [MakeItem()], Now);
        var newer = CustomerOrder.Create(userId, [MakeItem()], Now.AddMinutes(5));
        var someoneElses = CustomerOrder.Create(Guid.CreateVersion7(), [MakeItem()], Now);

        await using var context = CreateContext();
        var repository = new OrderRepository(context);
        await repository.AddAsync(older, OrderSaga.Start(older.Id, Now).Saga, [MakePendingEvent(older.Id)], Guid.CreateVersion7(), Now, CancellationToken.None);
        await repository.AddAsync(newer, OrderSaga.Start(newer.Id, Now).Saga, [MakePendingEvent(newer.Id)], Guid.CreateVersion7(), Now, CancellationToken.None);
        await repository.AddAsync(someoneElses, OrderSaga.Start(someoneElses.Id, Now).Saga, [MakePendingEvent(someoneElses.Id)], Guid.CreateVersion7(), Now, CancellationToken.None);

        await using var verifyContext = CreateContext();
        var page = await new OrderRepository(verifyContext).ListAsync(userId, status: null, page: 1, pageSize: 20, CancellationToken.None);

        page.Total.ShouldBe(2);
        page.Items.Select(o => o.Id).ShouldBe([newer.Id, older.Id]);
    }

    [Fact]
    public async Task ListAsync_Paginates()
    {
        var userId = Guid.CreateVersion7();
        await using var context = CreateContext();
        var repository = new OrderRepository(context);
        for (var i = 0; i < 3; i++)
        {
            var order = CustomerOrder.Create(userId, [MakeItem()], Now.AddMinutes(i));
            await repository.AddAsync(order, OrderSaga.Start(order.Id, Now).Saga, [MakePendingEvent(order.Id)], Guid.CreateVersion7(), Now, CancellationToken.None);
        }

        await using var verifyContext = CreateContext();
        var page = await new OrderRepository(verifyContext).ListAsync(userId, status: null, page: 1, pageSize: 2, CancellationToken.None);

        page.Total.ShouldBe(3);
        page.Items.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ListAsync_FiltersByStatus()
    {
        var userId = Guid.CreateVersion7();
        var created = CustomerOrder.Create(userId, [MakeItem()], Now);
        var confirmed = CustomerOrder.Create(userId, [MakeItem()], Now.AddMinutes(1));
        confirmed.Confirm();

        await using var context = CreateContext();
        var repository = new OrderRepository(context);
        await repository.AddAsync(created, OrderSaga.Start(created.Id, Now).Saga, [MakePendingEvent(created.Id)], Guid.CreateVersion7(), Now, CancellationToken.None);
        await repository.AddAsync(confirmed, OrderSaga.Start(confirmed.Id, Now).Saga, [MakePendingEvent(confirmed.Id)], Guid.CreateVersion7(), Now, CancellationToken.None);

        await using var verifyContext = CreateContext();
        var page = await new OrderRepository(verifyContext).ListAsync(userId, OrderStatus.Confirmed, page: 1, pageSize: 20, CancellationToken.None);

        page.Items.Select(o => o.Id).ShouldBe([confirmed.Id]);
    }

    // The database is shared by the whole class, so the two orders are dated
    // a year after every other test's rows and checked as the top of the
    // first page rather than by an exact total.
    [Fact]
    public async Task ListAsync_WithoutAUser_ReturnsEveryUsersOrders()
    {
        var first = CustomerOrder.Create(Guid.CreateVersion7(), [MakeItem()], Now.AddYears(1));
        var second = CustomerOrder.Create(Guid.CreateVersion7(), [MakeItem()], Now.AddYears(1).AddMinutes(1));

        await using var context = CreateContext();
        var repository = new OrderRepository(context);
        await repository.AddAsync(first, OrderSaga.Start(first.Id, Now).Saga, [MakePendingEvent(first.Id)], Guid.CreateVersion7(), Now, CancellationToken.None);
        await repository.AddAsync(second, OrderSaga.Start(second.Id, Now).Saga, [MakePendingEvent(second.Id)], Guid.CreateVersion7(), Now, CancellationToken.None);

        await using var verifyContext = CreateContext();
        var page = await new OrderRepository(verifyContext).ListAsync(userId: null, status: null, page: 1, pageSize: 2, CancellationToken.None);

        page.Items.Select(o => o.Id).ShouldBe([second.Id, first.Id]);
    }
}
