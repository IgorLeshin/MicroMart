using Inventory.Domain;

namespace Inventory.Application.Tests;

// In-memory stand-in for the Infrastructure transaction: records what the
// handler asked for, so a test can assert "what was committed" without a
// database. Locking is not modeled - concurrency is covered by
// Inventory.Infrastructure.Tests against real PostgreSQL.
public sealed class FakeReservationRepository : IReservationRepository
{
    public HashSet<Guid> ProcessedEventIds { get; } = [];
    public Dictionary<Guid, Stock> Stocks { get; } = [];
    public Dictionary<Guid, Reservation> Reservations { get; } = [];
    public List<PendingEvent> Outbox { get; } = [];
    public int Commits { get; private set; }

    public Task<Reservation?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(Reservations.GetValueOrDefault(orderId));

    public Task<IReservationTransaction> BeginAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReservationTransaction>(new Transaction(this));

    // Buffers writes until CommitAsync, like a real transaction - a handler
    // that forgets to commit leaves the fake untouched. Stock/Reservation
    // mutations are in-memory objects, so those are visible immediately;
    // tests assert them only after a committed path.
    private sealed class Transaction(FakeReservationRepository owner) : IReservationTransaction
    {
        private readonly List<Action> _pending = [];

        public Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) =>
            Task.FromResult(owner.ProcessedEventIds.Contains(eventId));

        public Task<Reservation?> GetReservationAsync(Guid orderId, CancellationToken cancellationToken) =>
            Task.FromResult(owner.Reservations.GetValueOrDefault(orderId));

        public Task<IReadOnlyDictionary<Guid, Stock>> LockStocksAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, Stock>>(
                owner.Stocks.Where(s => productIds.Contains(s.Key)).ToDictionary(s => s.Key, s => s.Value));

        public void AddReservation(Reservation reservation) => _pending.Add(() => owner.Reservations.Add(reservation.OrderId, reservation));

        public void Enqueue(PendingEvent pendingEvent, DateTimeOffset now) => _pending.Add(() => owner.Outbox.Add(pendingEvent));

        public void MarkProcessed(Guid eventId, DateTimeOffset now) => _pending.Add(() => owner.ProcessedEventIds.Add(eventId));

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            _pending.ForEach(apply => apply());
            owner.Commits++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
