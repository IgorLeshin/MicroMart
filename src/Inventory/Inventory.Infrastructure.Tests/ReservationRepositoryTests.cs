using BuildingBlocks.Messaging;
using Inventory.Application;
using Inventory.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Tests;

// The real transaction against PostgreSQL: what the Application tests fake
// (atomic commit, rollback, row locks) is proven here.
public sealed class ReservationRepositoryTests : PostgresIntegrationTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    private async Task<Guid> SeedStockAsync(int quantity)
    {
        var productId = Guid.CreateVersion7();
        await using var context = CreateContext();
        await new StockRepository(context).SetAsync(productId, quantity, Now, CancellationToken.None);
        return productId;
    }

    private async Task<ReserveStockOutcome> ReserveAsync(Guid orderId, params ReservationItem[] items)
    {
        await using var context = CreateContext();
        var handler = new ReserveStockHandler(new ReservationRepository(context), TimeProvider.System);
        return await handler.HandleAsync(new ReserveStockCommand(Guid.CreateVersion7(), orderId, items));
    }

    private async Task<int> QuantityOfAsync(Guid productId)
    {
        await using var context = CreateContext();
        return (await context.Stocks.AsNoTracking().SingleAsync(s => s.ProductId == productId)).Quantity;
    }

    private async Task<List<OutboxMessage>> OutboxForAsync(Guid orderId)
    {
        await using var context = CreateContext();
        var key = orderId.ToString();
        return await context.Set<OutboxMessage>().AsNoTracking().Where(m => m.Key == key).ToListAsync();
    }

    [Fact]
    public async Task Reserve_CommitsReservationStockOutboxAndProcessedTogether()
    {
        var productId = await SeedStockAsync(10);
        var orderId = Guid.CreateVersion7();

        var outcome = await ReserveAsync(orderId, new ReservationItem(productId, 3));

        outcome.ShouldBe(ReserveStockOutcome.Reserved);
        (await QuantityOfAsync(productId)).ShouldBe(7);
        await using var context = CreateContext();
        var reservation = await new ReservationRepository(context).GetByOrderIdAsync(orderId, CancellationToken.None);
        reservation.ShouldNotBeNull();
        reservation.Status.ShouldBe(ReservationStatus.Reserved);
        reservation.Items.ShouldBe([new ReservationItem(productId, 3)]);
        (await OutboxForAsync(orderId)).ShouldHaveSingleItem().Type.ShouldBe("reservation.created");
        (await context.Set<ProcessedMessage>().CountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Reserve_WithAShortage_LeavesStockAndQueuesOnlyTheRejection()
    {
        var enough = await SeedStockAsync(10);
        var scarce = await SeedStockAsync(1);
        var orderId = Guid.CreateVersion7();

        var outcome = await ReserveAsync(orderId, new ReservationItem(enough, 2), new ReservationItem(scarce, 2));

        outcome.ShouldBe(ReserveStockOutcome.Rejected);
        (await QuantityOfAsync(enough)).ShouldBe(10);
        (await QuantityOfAsync(scarce)).ShouldBe(1);
        await using var context = CreateContext();
        (await new ReservationRepository(context).GetByOrderIdAsync(orderId, CancellationToken.None)).ShouldBeNull();
        (await OutboxForAsync(orderId)).ShouldHaveSingleItem().Type.ShouldBe("reservation.rejected");
    }

    [Fact]
    public async Task Release_ReturnsTheUnitsAndMarksTheReservationReleased()
    {
        var productId = await SeedStockAsync(10);
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(orderId, new ReservationItem(productId, 4));

        await using (var context = CreateContext())
        {
            var handler = new ReleaseReservationHandler(new ReservationRepository(context), TimeProvider.System);
            (await handler.HandleAsync(new ReleaseReservationCommand(Guid.CreateVersion7(), orderId)))
                .ShouldBe(ReleaseReservationOutcome.Released);
        }

        (await QuantityOfAsync(productId)).ShouldBe(10);
        await using var verify = CreateContext();
        (await new ReservationRepository(verify).GetByOrderIdAsync(orderId, CancellationToken.None))!
            .Status.ShouldBe(ReservationStatus.Released);
    }

    [Fact]
    public async Task DisposingWithoutCommit_RollsEverythingBack()
    {
        var productId = await SeedStockAsync(10);
        var eventId = Guid.CreateVersion7();

        await using (var context = CreateContext())
        {
            await using var transaction = await new ReservationRepository(context).BeginAsync(CancellationToken.None);
            var stocks = await transaction.LockStocksAsync([productId], CancellationToken.None);
            stocks[productId].Reserve(5, Now);
            transaction.MarkProcessed(eventId, Now);
        }

        (await QuantityOfAsync(productId)).ShouldBe(10);
        await using var verify = CreateContext();
        (await verify.Set<ProcessedMessage>().AnyAsync(m => m.EventId == eventId)).ShouldBeFalse();
    }

    // docs/07: the row lock is what keeps parallel reservations from both
    // seeing the same available quantity. 10 orders race for 5 units, one
    // unit each: exactly 5 win, the rest are rejected, stock never goes
    // below zero.
    [Fact]
    public async Task ParallelReservations_ForTheLastUnits_NeverOversell()
    {
        var productId = await SeedStockAsync(5);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => Task.Run(() => ReserveAsync(Guid.CreateVersion7(), new ReservationItem(productId, 1)))));

        outcomes.Count(o => o == ReserveStockOutcome.Reserved).ShouldBe(5);
        outcomes.Count(o => o == ReserveStockOutcome.Rejected).ShouldBe(5);
        (await QuantityOfAsync(productId)).ShouldBe(0);
    }

    // Security review M2: two release-reservation for one order (different
    // eventIds - e.g. overlapping consumers during a rebalance) must return
    // the units once. Both read Status = Reserved unless the reservation row
    // itself is locked before the check.
    [Fact]
    public async Task ParallelReleases_OfOneReservation_ReturnTheUnitsOnce()
    {
        var productId = await SeedStockAsync(10);
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(orderId, new ReservationItem(productId, 4));

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            await using var context = CreateContext();
            var handler = new ReleaseReservationHandler(new ReservationRepository(context), TimeProvider.System);
            return await handler.HandleAsync(new ReleaseReservationCommand(Guid.CreateVersion7(), orderId));
        })));

        outcomes.Count(o => o == ReleaseReservationOutcome.Released).ShouldBe(1);
        (await QuantityOfAsync(productId)).ShouldBe(10);
    }

    // Code review step 4: the idempotent paths against real constraints, not
    // only against the in-memory fake.
    [Fact]
    public async Task Reserve_TheSameEventTwice_ReservesOnce()
    {
        var productId = await SeedStockAsync(10);
        var command = new ReserveStockCommand(Guid.CreateVersion7(), Guid.CreateVersion7(), [new(productId, 3)]);

        var outcomes = new List<ReserveStockOutcome>();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await using var context = CreateContext();
            outcomes.Add(await new ReserveStockHandler(new ReservationRepository(context), TimeProvider.System).HandleAsync(command));
        }

        outcomes.ShouldBe([ReserveStockOutcome.Reserved, ReserveStockOutcome.Duplicate]);
        (await QuantityOfAsync(productId)).ShouldBe(7);
        (await OutboxForAsync(command.OrderId)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Reserve_ASecondEventForAReservedOrder_ChangesNothing()
    {
        var productId = await SeedStockAsync(10);
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(orderId, new ReservationItem(productId, 3));

        var outcome = await ReserveAsync(orderId, new ReservationItem(productId, 3));

        outcome.ShouldBe(ReserveStockOutcome.AlreadyReserved);
        (await QuantityOfAsync(productId)).ShouldBe(7);
        (await OutboxForAsync(orderId)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Release_ASecondTime_ReturnsNothingMore()
    {
        var productId = await SeedStockAsync(10);
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(orderId, new ReservationItem(productId, 4));

        var outcomes = new List<ReleaseReservationOutcome>();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await using var context = CreateContext();
            var handler = new ReleaseReservationHandler(new ReservationRepository(context), TimeProvider.System);
            outcomes.Add(await handler.HandleAsync(new ReleaseReservationCommand(Guid.CreateVersion7(), orderId)));
        }

        outcomes.ShouldBe([ReleaseReservationOutcome.Released, ReleaseReservationOutcome.NothingToRelease]);
        (await QuantityOfAsync(productId)).ShouldBe(10);
    }

    [Fact]
    public async Task Database_RejectsANegativeStockLevel()
    {
        var productId = await SeedStockAsync(1);
        await using var context = CreateContext();

        await Should.ThrowAsync<Npgsql.PostgresException>(() =>
            context.Database.ExecuteSqlAsync($"UPDATE stocks SET quantity = -1 WHERE product_id = {productId}"));
    }
}
