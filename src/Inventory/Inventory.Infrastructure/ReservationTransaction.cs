using BuildingBlocks.Messaging;
using Inventory.Application;
using Inventory.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Inventory.Infrastructure;

// IReservationTransaction over one EF Core context and one explicit database
// transaction. Explicit (not just one SaveChanges, as Order's AddAsync does)
// because the row locks taken by LockStocksAsync must be held from the read
// until the commit - SaveChanges alone would only open a transaction at the
// write.
internal sealed class ReservationTransaction(InventoryDbContext context, IDbContextTransaction transaction)
    : IReservationTransaction
{
    public Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) =>
        context.ProcessedMessages.AsNoTracking().AnyAsync(m => m.EventId == eventId, cancellationToken);

    // Per-order advisory lock first, then the read (code + security review,
    // step 4): without it two events for one order (different eventIds, e.g.
    // overlapping consumers in a rebalance) both read the same status - two
    // releases returned the units twice. A row lock would not do: before the
    // first reservation the row does not exist, so there is nothing to lock.
    // pg_advisory_xact_lock is held until commit/rollback; a hash collision
    // between two orders only serializes them. Lock order everywhere: order,
    // then stock rows by product_id - so no deadlocks.
    public async Task<Reservation?> GetReservationAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var lockKey = orderId.ToString();
        await context.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", cancellationToken);
        return await context.Reservations.SingleOrDefaultAsync(r => r.OrderId == orderId, cancellationToken);
    }

    // SELECT ... FOR UPDATE: a pessimistic row lock instead of the conditional
    // UPDATE docs/07 first sketched - the domain needs every item's actual
    // quantity to report exact shortages (reservation.rejected), and the lock
    // keeps those numbers true until commit. A concurrent reservation waits
    // here; PUT /stock (StockRepository.SetAsync, no lock) waits only at its
    // UPDATE and then overwrites with its absolute value - last write wins,
    // as inventory.openapi.yaml defines PUT.
    // ORDER BY product_id: every transaction locks rows in the same order, so
    // two orders sharing products cannot deadlock each other.
    public async Task<IReadOnlyDictionary<Guid, Stock>> LockStocksAsync(
        IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken)
    {
        var ids = productIds.ToArray();
        return await context.Stocks
            .FromSql($"SELECT * FROM stocks WHERE product_id = ANY({ids}) ORDER BY product_id FOR UPDATE")
            .ToDictionaryAsync(s => s.ProductId, cancellationToken);
    }

    public void AddReservation(Reservation reservation) => context.Reservations.Add(reservation);

    public void Enqueue(PendingEvent pendingEvent, DateTimeOffset now) =>
        context.OutboxMessages.Add(new OutboxMessage
        {
            Id = pendingEvent.Id,
            Type = pendingEvent.Type,
            Key = pendingEvent.Key,
            Payload = pendingEvent.Payload,
            OccurredAt = now,
        });

    public void MarkProcessed(Guid eventId, DateTimeOffset now) =>
        context.ProcessedMessages.Add(new ProcessedMessage { EventId = eventId, ProcessedAt = now });

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    // Without CommitAsync this rolls back - including the row locks.
    public ValueTask DisposeAsync() => transaction.DisposeAsync();
}
