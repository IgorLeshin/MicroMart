namespace Payment.Application;

// FR-PAY-02 compensation: order.cancelled -> refund a Succeeded payment.
// Same shape as the charge: provider call first, then one save. A crash in
// between redelivers the event, and the refund is repeated with the same
// idempotency key (orderId), which a provider answers without refunding twice.
public sealed class RefundPaymentHandler(IPaymentRepository repository, IPaymentProvider provider, TimeProvider timeProvider)
{
    public async Task<RefundPaymentOutcome> HandleAsync(RefundPaymentCommand command, CancellationToken cancellationToken = default)
    {
        if (await repository.IsProcessedAsync(command.EventId, cancellationToken))
        {
            return RefundPaymentOutcome.Duplicate;
        }

        var outcome = RefundPaymentOutcome.NothingToRefund;
        var payment = await repository.GetByOrderIdAsync(command.OrderId, cancellationToken);
        if (payment is { NeedsRefund: true })
        {
            await provider.RefundAsync(payment.OrderId, payment.Amount, cancellationToken);
            payment.MarkRefunded(timeProvider.GetUtcNow());
            outcome = RefundPaymentOutcome.Refunded;
        }

        repository.MarkProcessed(command.EventId, timeProvider.GetUtcNow());
        await repository.SaveChangesAsync(cancellationToken);
        return outcome;
    }
}
