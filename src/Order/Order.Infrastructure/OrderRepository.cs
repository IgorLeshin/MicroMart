using BuildingBlocks.Messaging;
using Order.Application;
using Order.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Order.Infrastructure;

public sealed class OrderRepository(OrderDbContext context) : IOrderRepository
{
    private static readonly OrderStatus[] InFlight = [OrderStatus.Created, OrderStatus.Confirmed];

    // One SaveChangesAsync call, one transaction (NFR-ARC-03): the order and
    // its outbox row either both commit or neither does.
    public async Task AddAsync(CustomerOrder order, PendingEvent pendingEvent, DateTimeOffset now, CancellationToken cancellationToken)
    {
        context.Orders.Add(order);
        AddToOutbox(pendingEvent, now);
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

    // Clear first: after a lost race the tracked instance holds the stale
    // status and the stale xmin - the retry must read what the winner wrote.
    public Task<CustomerOrder?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        return context.Orders.SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
    }

    public Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) =>
        context.ProcessedMessages.AsNoTracking().AnyAsync(m => m.EventId == eventId, cancellationToken);

    // xmin is the concurrency token (CustomerOrderConfiguration): EF adds
    // "WHERE xmin = <value read>" to the UPDATE, and 0 rows affected means
    // someone else changed the order in between.
    public async Task SaveTransitionAsync(
        PendingEvent? pendingEvent, Guid? processedEventId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (pendingEvent is not null)
        {
            AddToOutbox(pendingEvent, now);
        }

        if (processedEventId is { } eventId)
        {
            context.ProcessedMessages.Add(new ProcessedMessage { EventId = eventId, ProcessedAt = now });
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new OrderConcurrencyException("The order changed while it was being transitioned.", ex);
        }
        catch (DbUpdateException ex) when (processedEventId is not null && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // The same event committed concurrently (overlapping consumers):
            // a retry finds it in processed_messages and returns Duplicate
            // instead of failing the message (code review, step 5).
            throw new OrderConcurrencyException("The event was processed concurrently.", ex);
        }
    }

    public async Task<IReadOnlyList<Guid>> ListOverdueAsync(DateTimeOffset createdBefore, int limit, CancellationToken cancellationToken) =>
        await context.Orders.AsNoTracking()
            .Where(o => InFlight.Contains(o.Status) && o.CreatedAt < createdBefore)
            .OrderBy(o => o.CreatedAt)
            .Take(limit)
            .Select(o => o.Id)
            .ToListAsync(cancellationToken);

    private void AddToOutbox(PendingEvent pendingEvent, DateTimeOffset now) =>
        context.OutboxMessages.Add(new OutboxMessage
        {
            Id = pendingEvent.Id,
            Type = pendingEvent.Type,
            Key = pendingEvent.Key,
            Payload = pendingEvent.Payload,
            OccurredAt = now,
        });
}
