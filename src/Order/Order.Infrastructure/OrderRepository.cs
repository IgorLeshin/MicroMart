using Order.Application;
using Order.Domain;

namespace Order.Infrastructure;

public sealed class OrderRepository(OrderDbContext context) : IOrderRepository
{
    // One SaveChangesAsync call, one transaction (NFR-ARC-03): the order and
    // its outbox row either both commit or neither does.
    public async Task AddAsync(
        CustomerOrder order,
        Guid outboxMessageId,
        string outboxMessageType,
        string outboxMessagePayload,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        context.Orders.Add(order);
        context.OutboxMessages.Add(new OutboxMessage
        {
            Id = outboxMessageId,
            Type = outboxMessageType,
            Payload = outboxMessagePayload,
            OccurredAt = now,
        });

        await context.SaveChangesAsync(cancellationToken);
    }
}
