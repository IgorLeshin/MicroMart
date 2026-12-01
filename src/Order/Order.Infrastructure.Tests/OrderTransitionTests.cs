using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Order.Application;
using Order.Domain;

namespace Order.Infrastructure.Tests;

// The transition runner against real PostgreSQL: the order, its saga, the
// commands and processed_messages commit together; xmin conflicts on either
// row and the retry that re-reads the winner (docs/07 "Orchestration").
public sealed class OrderTransitionTests : PostgresIntegrationTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    private async Task<CustomerOrder> SeedAsync(DateTimeOffset? createdAt = null)
    {
        var order = CustomerOrder.Create(
            Guid.CreateVersion7(), [new OrderItem(Guid.CreateVersion7(), "Widget", 1, Money.Create(10m, "EUR"))], createdAt ?? Now);
        var (saga, commands) = OrderSaga.Start(order.Id, order.CreatedAt);
        await using var context = CreateContext();

        // Outbox time from the real clock, like the transitions below (they
        // use TimeProvider.System) - the outbox is read in OccurredAt order.
        var occurredAt = TimeProvider.System.GetUtcNow();
        var messages = commands.Select(c => OrderCommands.Build(c, order, null, occurredAt)).ToList();
        await new OrderRepository(context).AddAsync(order, saga, messages, Guid.CreateVersion7(), occurredAt, CancellationToken.None);
        return order;
    }

    private async Task<(CustomerOrder Order, OrderSaga Saga)> ReloadAsync(Guid orderId)
    {
        await using var context = CreateContext();
        return (await context.Orders.AsNoTracking().SingleAsync(o => o.Id == orderId),
                await context.Sagas.AsNoTracking().SingleAsync(s => s.OrderId == orderId));
    }

    private async Task<List<string>> OutboxTypesAsync(Guid orderId)
    {
        await using var context = CreateContext();
        var key = orderId.ToString();
        return await context.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.Key == key).OrderBy(m => m.OccurredAt).ThenBy(m => m.Id).Select(m => m.Type).ToListAsync();
    }

    private static ReservationOutcomeHandler Reservations(IOrderRepository repository) =>
        new(new OrderTransitionRunner(repository, TimeProvider.System));

    private static PaymentOutcomeHandler Payments(IOrderRepository repository) =>
        new(new OrderTransitionRunner(repository, TimeProvider.System));

    [Fact]
    public async Task Reserved_CommitsOrderSagaCommandAndProcessedTogether()
    {
        var order = await SeedAsync();
        var eventId = Guid.CreateVersion7();

        await using (var context = CreateContext())
        {
            (await Reservations(new OrderRepository(context)).HandleReservedAsync(eventId, order.Id)).Status.ShouldBe(TransitionStatus.Applied);
        }

        var (reloaded, saga) = await ReloadAsync(order.Id);
        reloaded.Status.ShouldBe(OrderStatus.Confirmed);
        saga.State.ShouldBe(SagaState.Charging);
        (await OutboxTypesAsync(order.Id)).ShouldBe(["reserve-stock", "charge-payment"]);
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
            staleRepository.SaveTransitionAsync([], null, Now, CancellationToken.None));
    }

    // docs/07 race "a cancellation and reservation.created": the reply
    // loses, its retry re-reads Compensating and the reply is ignored - one
    // final state and the compensation sent exactly once.
    [Fact]
    public async Task ALostRace_IsRetriedAgainstTheWinnersState()
    {
        var order = await SeedAsync();
        var eventId = Guid.CreateVersion7();

        await using var context = CreateContext();
        var repository = new InterferingRepository(new OrderRepository(context), () => CancelElsewhereAsync(order.Id));
        var result = await Reservations(repository).HandleReservedAsync(eventId, order.Id);

        result.Status.ShouldBe(TransitionStatus.NotAllowed);
        repository.Interfered.ShouldBeTrue();
        var (reloaded, saga) = await ReloadAsync(order.Id);
        reloaded.CancellationReason.ShouldBe(CancellationReason.CustomerRequest);
        saga.State.ShouldBe(SagaState.Compensating);
        (await OutboxTypesAsync(order.Id)).ShouldBe(["reserve-stock", "release-reservation"]);
        await using var verify = CreateContext();
        (await new OrderRepository(verify).IsProcessedAsync(eventId, CancellationToken.None)).ShouldBeTrue();
    }

    // The two compensation confirmations change only the saga row. Without
    // its own row version the second writer would decide on the stale flag
    // it read ("refund still pending") and leave the saga Compensating
    // forever, with both flags cleared.
    [Fact]
    public async Task TwoConfirmationsAtOnce_BothCount()
    {
        var order = await SeedAsync();
        await using (var context = CreateContext())
        {
            await Reservations(new OrderRepository(context)).HandleReservedAsync(Guid.CreateVersion7(), order.Id);
        }

        await CancelElsewhereAsync(order.Id);

        await using var released = CreateContext();
        var repository = new InterferingRepository(new OrderRepository(released), async () =>
        {
            await using var other = CreateContext();
            await Payments(new OrderRepository(other)).HandleRefundedAsync(Guid.CreateVersion7(), order.Id);
        });
        (await Reservations(repository).HandleReleasedAsync(Guid.CreateVersion7(), order.Id)).Status.ShouldBe(TransitionStatus.Applied);

        repository.Interfered.ShouldBeTrue();
        var (_, saga) = await ReloadAsync(order.Id);
        saga.State.ShouldBe(SagaState.Compensated);
    }

    // Two consumers apply the same reply at once and nothing changes
    // (ignored reply): only processed_messages collides. The loser must end
    // as Duplicate, not fail the message.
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
            await Reservations(new OrderRepository(other)).HandleReservedAsync(eventId, order.Id);
        });
        var result = await Reservations(repository).HandleReservedAsync(eventId, order.Id);

        repository.Interfered.ShouldBeTrue();
        result.Status.ShouldBe(TransitionStatus.Duplicate);
    }

    [Fact]
    public async Task ListOverdueAsync_ReturnsOnlyInFlightSagasPastTheCutoff_OldestFirst()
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

    [Fact]
    public async Task ListStuckCompensationsAsync_ReturnsOnlyCompensatingSagasNotUpdatedSinceTheCutoff()
    {
        var stuck = await SeedAsync();
        await CancelElsewhereAsync(stuck.Id);
        await SeedAsync();

        await using var context = CreateContext();
        var repository = new OrderRepository(context);

        (await repository.ListStuckCompensationsAsync(DateTimeOffset.UtcNow.AddMinutes(1), 10, CancellationToken.None))
            .ShouldHaveSingleItem().OrderId.ShouldBe(stuck.Id);
        (await repository.ListStuckCompensationsAsync(DateTimeOffset.UtcNow.AddMinutes(-1), 10, CancellationToken.None))
            .ShouldBeEmpty();
    }

    // A cancellation by an admin in another connection, through the real
    // handler: order Cancelled (CustomerRequest), saga Compensating.
    private async Task CancelElsewhereAsync(Guid orderId)
    {
        await using var context = CreateContext();
        var repository = new OrderRepository(context);
        await new CancelOrderHandler(repository, new OrderTransitionRunner(repository, TimeProvider.System))
            .HandleAsync(new OrderCaller(Guid.CreateVersion7(), IsAdmin: true), orderId);
    }

    // Runs a competing transition in another connection right before the
    // first save - a deterministic lost race.
    private sealed class InterferingRepository(IOrderRepository inner, Func<Task> interfere) : IOrderRepository
    {
        public bool Interfered { get; private set; }

        public Task<bool> AddAsync(
            CustomerOrder order, OrderSaga saga, IReadOnlyList<PendingEvent> messages, Guid idempotencyKey,
            DateTimeOffset now, CancellationToken cancellationToken) =>
            inner.AddAsync(order, saga, messages, idempotencyKey, now, cancellationToken);

        public Task<CustomerOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => inner.GetByIdAsync(id, cancellationToken);

        public Task<OrderPage> ListAsync(
            Guid? userId, OrderStatus? status, int page, int pageSize, CancellationToken cancellationToken) =>
            inner.ListAsync(userId, status, page, pageSize, cancellationToken);

        public Task<CustomerOrder?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) => inner.GetForUpdateAsync(id, cancellationToken);

        public Task<OrderSaga?> GetSagaForUpdateAsync(Guid orderId, CancellationToken cancellationToken) =>
            inner.GetSagaForUpdateAsync(orderId, cancellationToken);

        public Task<OrderSaga?> GetSagaAsync(Guid orderId, CancellationToken cancellationToken) => inner.GetSagaAsync(orderId, cancellationToken);

        public Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) => inner.IsProcessedAsync(eventId, cancellationToken);

        public async Task SaveTransitionAsync(
            IReadOnlyList<PendingEvent> messages, Guid? processedEventId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (!Interfered)
            {
                Interfered = true;
                await interfere();
            }

            await inner.SaveTransitionAsync(messages, processedEventId, now, cancellationToken);
        }

        public Task<IReadOnlyList<Guid>> ListOverdueAsync(DateTimeOffset createdBefore, int limit, CancellationToken cancellationToken) =>
            inner.ListOverdueAsync(createdBefore, limit, cancellationToken);

        public Task<IReadOnlyList<OrderSaga>> ListStuckCompensationsAsync(
            DateTimeOffset updatedBefore, int limit, CancellationToken cancellationToken) =>
            inner.ListStuckCompensationsAsync(updatedBefore, limit, cancellationToken);
    }
}
