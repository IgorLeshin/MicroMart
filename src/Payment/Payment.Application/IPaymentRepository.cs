using Payment.Domain;

namespace Payment.Application;

// Port (ADR-0017 dependency-inversion): implemented by Payment.Infrastructure.
// One unit of work per call to SaveChangesAsync: the payment, the outbox row
// and the processed_messages row commit together or not at all
// (NFR-ARC-03/04). No explicit transaction and no locks - the provider call
// happens between the reads and the save, outside any transaction (docs/07);
// the unique order_id index and the xmin token catch a concurrent writer.
public interface IPaymentRepository
{
    Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken);

    // Tracked: changes made through the returned payment are saved by
    // SaveChangesAsync. Null when the order has no payment (yet).
    Task<OrderPayment?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken);

    void Add(OrderPayment payment);

    void Enqueue(PendingEvent pendingEvent, DateTimeOffset now);

    void MarkProcessed(Guid eventId, DateTimeOffset now);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
