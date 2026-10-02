using Payment.Domain;

namespace Payment.Application.Tests;

// In-memory IPaymentRepository. Pending changes become visible only on
// SaveChangesAsync, like EF Core, so a test can tell "changed but not saved"
// from "saved".
internal sealed class FakePaymentRepository : IPaymentRepository
{
    private readonly List<OrderPayment> _pendingPayments = [];
    private readonly List<PendingEvent> _pendingOutbox = [];
    private readonly List<Guid> _pendingProcessed = [];

    public Dictionary<Guid, OrderPayment> Payments { get; } = [];
    public List<PendingEvent> Outbox { get; } = [];
    public HashSet<Guid> ProcessedEventIds { get; } = [];
    public int Saves { get; private set; }

    public Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) =>
        Task.FromResult(ProcessedEventIds.Contains(eventId));

    public Task<OrderPayment?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(Payments.GetValueOrDefault(orderId));

    public void Add(OrderPayment payment) => _pendingPayments.Add(payment);

    public void Enqueue(PendingEvent pendingEvent, DateTimeOffset now) => _pendingOutbox.Add(pendingEvent);

    public void MarkProcessed(Guid eventId, DateTimeOffset now) => _pendingProcessed.Add(eventId);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        foreach (var payment in _pendingPayments)
        {
            Payments.Add(payment.OrderId, payment);
        }

        Outbox.AddRange(_pendingOutbox);
        ProcessedEventIds.UnionWith(_pendingProcessed);
        _pendingPayments.Clear();
        _pendingOutbox.Clear();
        _pendingProcessed.Clear();
        Saves++;
        return Task.CompletedTask;
    }
}
