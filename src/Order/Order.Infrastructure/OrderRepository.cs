using BuildingBlocks.Messaging;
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

    public async Task<OrderPage> ListByUserIdAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = context.Orders.AsNoTracking().Where(o => o.UserId == userId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new OrderPage(items, page, pageSize, total);
    }
}
