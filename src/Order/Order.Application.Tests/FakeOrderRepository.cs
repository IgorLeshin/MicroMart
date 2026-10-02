using Order.Domain;

namespace Order.Application.Tests;

// In-memory IOrderRepository. Returns the stored instance itself, so a
// "retry after a concurrency conflict that then succeeds" cannot be modeled
// here (the instance is already mutated) - that path is proven against real
// PostgreSQL in Order.Infrastructure.Tests. ConflictsToThrow only lets a test
// see the runner give up.
public sealed class FakeOrderRepository : IOrderRepository
{
    public Dictionary<Guid, CustomerOrder> Orders { get; } = [];
    public HashSet<Guid> ProcessedEventIds { get; } = [];
    public List<PendingEvent> Outbox { get; } = [];
    public int SaveCalls { get; private set; }
    public int ConflictsToThrow { get; set; }
    public HashSet<Guid> FailingOrderIds { get; } = [];

    public Task AddAsync(CustomerOrder order, PendingEvent pendingEvent, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Orders.Add(order.Id, order);
        Outbox.Add(pendingEvent);
        return Task.CompletedTask;
    }

    public Task<CustomerOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Orders.GetValueOrDefault(id));

    public Task<CustomerOrder?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        FailingOrderIds.Contains(id)
            ? throw new InvalidOperationException("Simulated failure for this order.")
            : Task.FromResult(Orders.GetValueOrDefault(id));

    public Task<OrderPage> ListByUserIdAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) =>
        Task.FromResult(ProcessedEventIds.Contains(eventId));

    public Task SaveTransitionAsync(
        PendingEvent? pendingEvent, Guid? processedEventId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        SaveCalls++;
        if (ConflictsToThrow > 0)
        {
            ConflictsToThrow--;
            throw new OrderConcurrencyException("Simulated concurrent update.");
        }

        if (pendingEvent is not null)
        {
            Outbox.Add(pendingEvent);
        }

        if (processedEventId is { } eventId)
        {
            ProcessedEventIds.Add(eventId);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Guid>> ListOverdueAsync(DateTimeOffset createdBefore, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(Orders.Values
            .Where(o => o.Status is OrderStatus.Created or OrderStatus.Confirmed && o.CreatedAt < createdBefore)
            .Take(limit)
            .Select(o => o.Id)
            .ToList());

    // Seeds an order already moved to status (through the real transitions).
    public CustomerOrder Seed(OrderStatus status, DateTimeOffset createdAt, Guid? userId = null)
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
}
