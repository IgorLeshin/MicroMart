using Inventory.Domain;

namespace Inventory.Application;

// One database transaction around a saga step (docs/07): the dedupe check,
// the stock change, the outbox row and the processed_messages row commit
// together or not at all (NFR-ARC-03/04). Disposing without CommitAsync rolls
// everything back. The decision itself stays in Domain (Reservation); this
// port only loads, locks and persists.
public interface IReservationTransaction : IAsyncDisposable
{
    Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken);

    // Locks the order until commit (whether or not a reservation exists yet),
    // so two events for one order never decide on the same stale status.
    // Tracked: changes made through the returned Reservation are saved on commit.
    Task<Reservation?> GetReservationAsync(Guid orderId, CancellationToken cancellationToken);

    // Loads the stock rows that exist among productIds and locks them until
    // commit, so nothing else changes their quantity between the check and
    // the update (docs/07, Inventory section). Missing products are simply
    // absent from the result.
    Task<IReadOnlyDictionary<Guid, Stock>> LockStocksAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken);

    void AddReservation(Reservation reservation);

    void Enqueue(PendingEvent pendingEvent, DateTimeOffset now);

    void MarkProcessed(Guid eventId, DateTimeOffset now);

    Task CommitAsync(CancellationToken cancellationToken);
}
