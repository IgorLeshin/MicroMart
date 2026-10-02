using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Payment.Application;
using Payment.Domain;

namespace Payment.Infrastructure;

public sealed class PaymentRepository(PaymentDbContext context) : IPaymentRepository
{
    public Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) =>
        context.ProcessedMessages.AsNoTracking().AnyAsync(m => m.EventId == eventId, cancellationToken);

    public Task<OrderPayment?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken) =>
        context.Payments.SingleOrDefaultAsync(p => p.OrderId == orderId, cancellationToken);

    public void Add(OrderPayment payment) => context.Payments.Add(payment);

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

    // One SaveChanges = one transaction: payment, outbox row and
    // processed_messages row together (NFR-ARC-03/04).
    public Task SaveChangesAsync(CancellationToken cancellationToken) => context.SaveChangesAsync(cancellationToken);
}
