using Order.Application;
using Order.Domain;
using Microsoft.EntityFrameworkCore;

namespace Order.Infrastructure;

public sealed class OrderRepository(OrderDbContext context) : IOrderRepository
{
    // One SaveChangesAsync call, one transaction (NFR-ARC-03): the order and
    // its outbox row either both commit or neither does.
    public async Task AddAsync(CustomerOrder order, PendingEvent pendingEvent, DateTimeOffset now, CancellationToken cancellationToken)
    {
        context.Orders.Add(order);
        context.OutboxMessages.Add(new OutboxMessage
        {
            Id = pendingEvent.Id,
            Type = pendingEvent.Type,
            Key = pendingEvent.Key,
            Payload = pendingEvent.Payload,
            OccurredAt = now,
        });

        await context.SaveChangesAsync(cancellationToken);
    }

    public Task<CustomerOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        context.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
}
