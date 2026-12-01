using Order.Domain;

namespace Order.Application.Tests;

// In-memory IOrderRepository. Returns the stored instances themselves, so a
// "retry after a concurrency conflict that then succeeds" cannot be modeled
// here (the instances are already mutated) - that path is proven against
// real PostgreSQL in Order.Infrastructure.Tests. ConflictsToThrow only lets
// a test see the runner give up.
public sealed class FakeOrderRepository : IOrderRepository
{
    public Dictionary<Guid, CustomerOrder> Orders { get; } = [];
    public Dictionary<Guid, OrderSaga> Sagas { get; } = [];
    public HashSet<Guid> ProcessedEventIds { get; } = [];
    public List<PendingEvent> Outbox { get; } = [];
    public int SaveCalls { get; private set; }
    public int ConflictsToThrow { get; set; }
    public HashSet<Guid> FailingOrderIds { get; } = [];

    public Task<bool> AddAsync(
        CustomerOrder order, OrderSaga saga, IReadOnlyList<PendingEvent> messages, Guid idempotencyKey,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        Orders.Add(order.Id, order);
        Sagas.Add(saga.OrderId, saga);
        Outbox.AddRange(messages);
        return Task.FromResult(true);
    }

    public Task<CustomerOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Orders.GetValueOrDefault(id));

    public Task<CustomerOrder?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        FailingOrderIds.Contains(id)
            ? throw new InvalidOperationException("Simulated failure for this order.")
            : Task.FromResult(Orders.GetValueOrDefault(id));

    public Task<OrderSaga?> GetSagaForUpdateAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(Sagas.GetValueOrDefault(orderId));

    public Task<OrderSaga?> GetSagaAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(Sagas.GetValueOrDefault(orderId));

    public int ListCalls { get; private set; }

    public Task<OrderPage> ListAsync(
        Guid? userId, OrderStatus? status, int page, int pageSize, CancellationToken cancellationToken)
    {
        ListCalls++;
        var matching = Orders.Values
            .Where(o => userId is null || o.UserId == userId)
            .Where(o => status is null || o.Status == status)
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id)
            .ToList();
        var items = matching.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return Task.FromResult(new OrderPage(items, page, pageSize, matching.Count));
    }

    public Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) =>
        Task.FromResult(ProcessedEventIds.Contains(eventId));

    public Task SaveTransitionAsync(
        IReadOnlyList<PendingEvent> messages, Guid? processedEventId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        SaveCalls++;
        if (ConflictsToThrow > 0)
        {
            ConflictsToThrow--;
            throw new OrderConcurrencyException("Simulated concurrent update.");
        }

        Outbox.AddRange(messages);
        if (processedEventId is { } eventId)
        {
            ProcessedEventIds.Add(eventId);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Guid>> ListOverdueAsync(DateTimeOffset createdBefore, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(Sagas.Values
            .Where(s => s.State is SagaState.Reserving or SagaState.Charging && s.CreatedAt < createdBefore)
            .OrderBy(s => s.CreatedAt)
            .Take(limit)
            .Select(s => s.OrderId)
            .ToList());

    public Task<IReadOnlyList<OrderSaga>> ListStuckCompensationsAsync(DateTimeOffset updatedBefore, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OrderSaga>>(Sagas.Values
            .Where(s => s.State == SagaState.Compensating && s.UpdatedAt < updatedBefore)
            .Take(limit)
            .ToList());

    // Seeds an order and its saga moved together to status (through the
    // real transitions), the way the orchestrator would have left them.
    // A Cancelled order was cancelled while Reserving (release pending).
    public CustomerOrder Seed(OrderStatus status, DateTimeOffset createdAt, Guid? userId = null)
    {
        var order = SeedWithoutSaga(status, createdAt, userId);
        var (saga, _) = OrderSaga.Start(order.Id, createdAt);
        if (status is OrderStatus.Confirmed or OrderStatus.Paid or OrderStatus.Completed)
        {
            saga.OnReserved(createdAt);
        }

        if (status is OrderStatus.Paid or OrderStatus.Completed)
        {
            saga.OnPaymentSucceeded(createdAt);
        }

        if (status is OrderStatus.Completed)
        {
            saga.Complete(createdAt);
        }

        if (status is OrderStatus.Cancelled)
        {
            saga.Cancel(createdAt);
        }

        Sagas.Add(order.Id, saga);
        return order;
    }

    // An order that reached a final status before orchestration existed
    // (docs/07 "Transition from choreography") - or a deliberately broken pairing in a test.
    public CustomerOrder SeedWithoutSaga(OrderStatus status, DateTimeOffset createdAt, Guid? userId = null)
    {
        var order = CustomerOrder.Create(
            userId ?? Guid.CreateVersion7(),
            [new OrderItem(Guid.CreateVersion7(), "Widget", 2, Money.Create(12.5m, "EUR"))],
            createdAt);
        if (status is OrderStatus.Confirmed or OrderStatus.Paid or OrderStatus.Completed)
        {
            order.Confirm();
        }

        if (status is OrderStatus.Paid or OrderStatus.Completed)
        {
            order.MarkPaid();
        }

        if (status is OrderStatus.Completed)
        {
            order.Complete();
        }

        if (status is OrderStatus.Cancelled)
        {
            order.Cancel(CancellationReason.CustomerRequest);
        }

        Orders.Add(order.Id, order);
        return order;
    }

    // What a cancellation that already happened left behind (another
    // writer, earlier): both the order and its saga.
    public void CancelBoth(CustomerOrder order, CancellationReason reason)
    {
        order.Cancel(reason);
        Sagas[order.Id].Cancel(order.CreatedAt);
    }
}
