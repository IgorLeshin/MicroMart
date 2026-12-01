using BuildingBlocks.Messaging;
using Order.Application;
using Order.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Order.Infrastructure;

public sealed class OrderRepository(OrderDbContext context) : IOrderRepository
{
    private static readonly SagaState[] InFlight = [SagaState.Reserving, SagaState.Charging];

    // One SaveChangesAsync call, one transaction (NFR-ARC-03, FR-ORD-04): the
    // order, its saga, the first commands and the idempotency key either all
    // commit or none does.
    public async Task<bool> AddAsync(
        CustomerOrder order, OrderSaga saga, IReadOnlyList<PendingEvent> messages, Guid idempotencyKey,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        context.Orders.Add(order);
        context.Sagas.Add(saga);
        AddToOutbox(messages, now);
        context.IdempotencyRecords.Add(
            new IdempotencyRecord { UserId = order.UserId, IdempotencyKey = idempotencyKey, OrderId = order.Id, CreatedAt = now });

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: IdempotencyRecordConfiguration.PrimaryKeyName,
        })
        {
            // Only this constraint: any other violation (an outbox id, an
            // order id) is a defect, not a lost race. Clear, so that the
            // rolled-back rows are not inserted by a later save.
            context.ChangeTracker.Clear();
            return false;
        }
    }

    public Task<CustomerOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        context.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<OrderPage> ListAsync(
        Guid? userId, OrderStatus? status, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = context.Orders.AsNoTracking();
        if (userId is { } owner)
        {
            query = query.Where(o => o.UserId == owner);
        }

        if (status is { } wanted)
        {
            query = query.Where(o => o.Status == wanted);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id) // equal CreatedAt must not repeat or skip rows across pages
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new OrderPage(items, page, pageSize, total);
    }

    // Clear first: after a lost race the tracked instances hold the stale
    // state and the stale xmin - the retry must read what the winner wrote.
    public Task<CustomerOrder?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        return context.Orders.SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
    }

    public Task<OrderSaga?> GetSagaForUpdateAsync(Guid orderId, CancellationToken cancellationToken) =>
        context.Sagas.SingleOrDefaultAsync(s => s.OrderId == orderId, cancellationToken);

    public Task<OrderSaga?> GetSagaAsync(Guid orderId, CancellationToken cancellationToken) =>
        context.Sagas.AsNoTracking().SingleOrDefaultAsync(s => s.OrderId == orderId, cancellationToken);

    public Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) =>
        context.ProcessedMessages.AsNoTracking().AnyAsync(m => m.EventId == eventId, cancellationToken);

    // xmin is the concurrency token of both orders and order_sagas: EF adds
    // "WHERE xmin = <value read>" to each UPDATE, and 0 rows affected means
    // someone else changed that row in between.
    public async Task SaveTransitionAsync(
        IReadOnlyList<PendingEvent> messages, Guid? processedEventId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        AddToOutbox(messages, now);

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
            throw new OrderConcurrencyException("The order or its saga changed while it was being transitioned.", ex);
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
        await context.Sagas.AsNoTracking()
            .Where(s => InFlight.Contains(s.State) && s.CreatedAt < createdBefore)
            .OrderBy(s => s.CreatedAt)
            .Take(limit)
            .Select(s => s.OrderId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<OrderSaga>> ListStuckCompensationsAsync(
        DateTimeOffset updatedBefore, int limit, CancellationToken cancellationToken) =>
        await context.Sagas.AsNoTracking()
            .Where(s => s.State == SagaState.Compensating && s.UpdatedAt < updatedBefore)
            .OrderBy(s => s.UpdatedAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

    // OccurredAt orders the relay (OutboxRelayService reads oldest first);
    // messages of one step share it, and they go to different topics.
    private void AddToOutbox(IReadOnlyList<PendingEvent> messages, DateTimeOffset now)
    {
        foreach (var message in messages)
        {
            context.OutboxMessages.Add(new OutboxMessage
            {
                Id = message.Id,
                Type = message.Type,
                Key = message.Key,
                Payload = message.Payload,
                OccurredAt = now,
            });
        }
    }
}
