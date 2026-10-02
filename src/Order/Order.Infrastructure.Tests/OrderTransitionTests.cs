using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Order.Application;
using Order.Domain;

namespace Order.Infrastructure.Tests;

// The transition runner against real PostgreSQL: atomic save, xmin
// conflicts and the retry that re-reads the winner (docs/07).
public sealed class OrderTransitionTests : PostgresIntegrationTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    private async Task<CustomerOrder> SeedAsync(DateTimeOffset? createdAt = null)
    {
        var order = CustomerOrder.Create(
            Guid.CreateVersion7(), [new OrderItem(Guid.CreateVersion7(), "Widget", 1, Money.Create(10m, "EUR"))], createdAt ?? Now);
        await using var context = CreateContext();
        // Outbox time from the real clock, like the transitions below (they
        // use TimeProvider.System) - the outbox is read in OccurredAt order.
        var occurredAt = TimeProvider.System.GetUtcNow();
        await new OrderRepository(context).AddAsync(order, OrderEvents.Created(order, occurredAt), occurredAt, CancellationToken.None);
        return order;
    }

    private async Task<CustomerOrder> ReloadAsync(Guid orderId)
    {
        await using var context = CreateContext();
        return await context.Orders.AsNoTracking().SingleAsync(o => o.Id == orderId);
    }

    private async Task<List<string>> OutboxTypesAsync(Guid orderId)
    {
        await using var context = CreateContext();
        var key = orderId.ToString();
        return await context.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.Key == key).OrderBy(m => m.OccurredAt).Select(m => m.Type).ToListAsync();
    }

    [Fact]
    public async Task Reserved_CommitsStatusEventAndProcessedTogether()
    {
        var order = await SeedAsync();
        var eventId = Guid.CreateVersion7();

        await using (var context = CreateContext())
        {
            var runner = new OrderTransitionRunner(new OrderRepository(context), TimeProvider.System);
            (await new ReservationOutcomeHandler(runner).HandleReservedAsync(eventId, order.Id)).Status.ShouldBe(TransitionStatus.Applied);
        }

        (await ReloadAsync(order.Id)).Status.ShouldBe(OrderStatus.Confirmed);
        (await OutboxTypesAsync(order.Id)).ShouldBe(["order.created", "order.confirmed"]);
        await using var verify = CreateContext();
        (await new OrderRepository(verify).IsProcessedAsync(eventId, CancellationToken.None)).ShouldBeTrue();
    }

    // A stale write must fail: the order was read as Created, someone else
    // cancelled it, and confirming the stale copy would overwrite that.
    [Fact]
    public async Task SavingAStaleOrder_ThrowsOrderConcurrencyException()
    {
        var order = await SeedAsync();
        await using var staleContext = CreateContext();
        var staleRepository = new OrderRepository(staleContext);
        var stale = (await staleRepository.GetForUpdateAsync(order.Id, CancellationToken.None))!;

        await CancelElsewhereAsync(order.Id);
        stale.Confirm();

        await Should.ThrowAsync<OrderConcurrencyException>(() =>
            staleRepository.SaveTransitionAsync(null, null, Now, CancellationToken.None));
    }

    // docs/07 race "the deadline and reservation.created": the reservation
    // loses, its retry re-reads Cancelled and the event is ignored - one
    // final status and exactly one follow-up event.
    [Fact]
    public async Task ALostRace_IsRetriedAgainstTheWinnersState()
    {
        var order = await SeedAsync();
        var eventId = Guid.CreateVersion7();

        await using var context = CreateContext();
        var repository = new InterferingRepository(new OrderRepository(context), () => CancelElsewhereAsync(order.Id));
        var result = await new ReservationOutcomeHandler(new OrderTransitionRunner(repository, TimeProvider.System))
            .HandleReservedAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.NotAllowed);
        repository.Interfered.ShouldBeTrue();
        (await ReloadAsync(order.Id)).CancellationReason.ShouldBe(CancellationReason.Timeout);
        (await OutboxTypesAsync(order.Id)).ShouldBe(["order.created", "order.cancelled"]);
        await using var verify = CreateContext();
        (await new OrderRepository(verify).IsProcessedAsync(eventId, CancellationToken.None)).ShouldBeTrue();
    }

    // Two consumers apply the same event at once and the order does not
    // change (ignored event): only processed_messages collides. The loser
    // must end as Duplicate, not fail the message.
    [Fact]
    public async Task TheSameEventCommittedConcurrently_EndsAsDuplicate()
    {
        var order = await SeedAsync();
        await CancelElsewhereAsync(order.Id);
        var eventId = Guid.CreateVersion7();

        await using var context = CreateContext();
        var repository = new InterferingRepository(new OrderRepository(context), async () =>
        {
            await using var other = CreateContext();
            await new ReservationOutcomeHandler(new OrderTransitionRunner(new OrderRepository(other), TimeProvider.System))
                .HandleReservedAsync(eventId, order.Id);
        });
        var result = await new ReservationOutcomeHandler(new OrderTransitionRunner(repository, TimeProvider.System))
            .HandleReservedAsync(eventId, order.Id);

        repository.Interfered.ShouldBeTrue();
        result.Status.ShouldBe(TransitionStatus.Duplicate);
    }

    [Fact]
    public async Task ListOverdueAsync_ReturnsOnlyInFlightOrdersPastTheCutoff_OldestFirst()
    {
        var oldest = await SeedAsync(Now.AddMinutes(-30));
        var old = await SeedAsync(Now.AddMinutes(-10));
        var fresh = await SeedAsync(Now.AddMinutes(-1));
        var oldButCancelled = await SeedAsync(Now.AddMinutes(-20));
        await CancelElsewhereAsync(oldButCancelled.Id);

        await using var context = CreateContext();
        var overdue = await new OrderRepository(context).ListOverdueAsync(Now.AddMinutes(-5), 10, CancellationToken.None);

        overdue.ShouldBe([oldest.Id, old.Id]);
        overdue.ShouldNotContain(fresh.Id);
    }

    private async Task CancelElsewhereAsync(Guid orderId)
    {
        await using var context = CreateContext();
        var runner = new OrderTransitionRunner(new OrderRepository(context), TimeProvider.System);
        await runner.RunAsync(
            orderId,
            sourceEventId: null,
            o => o.Cancel(CancellationReason.Timeout),
            (o, now) => OrderEvents.Cancelled(o, causationId: null, now),
            CancellationToken.None);
    }

    // Runs a competing transition in another connection right before the
    // first save - a deterministic lost race.
    private sealed class InterferingRepository(IOrderRepository inner, Func<Task> interfere) : IOrderRepository
    {
        public bool Interfered { get; private set; }

        public Task AddAsync(CustomerOrder order, PendingEvent pendingEvent, DateTimeOffset now, CancellationToken cancellationToken) =>
            inner.AddAsync(order, pendingEvent, now, cancellationToken);

        public Task<CustomerOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => inner.GetByIdAsync(id, cancellationToken);

        public Task<OrderPage> ListByUserIdAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken) =>
            inner.ListByUserIdAsync(userId, page, pageSize, cancellationToken);

        public Task<CustomerOrder?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) => inner.GetForUpdateAsync(id, cancellationToken);

        public Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) => inner.IsProcessedAsync(eventId, cancellationToken);

        public async Task SaveTransitionAsync(PendingEvent? pendingEvent, Guid? processedEventId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (!Interfered)
            {
                Interfered = true;
                await interfere();
            }

            await inner.SaveTransitionAsync(pendingEvent, processedEventId, now, cancellationToken);
        }

        public Task<IReadOnlyList<Guid>> ListOverdueAsync(DateTimeOffset createdBefore, int limit, CancellationToken cancellationToken) =>
            inner.ListOverdueAsync(createdBefore, limit, cancellationToken);
    }
}
