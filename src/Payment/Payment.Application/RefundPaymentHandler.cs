namespace Payment.Application;

// FR-PAY-02 compensation: refund-payment -> refund a Succeeded payment and
// answer payment.refunded either way (docs/07 "Orchestration": "nothing to
// refund" is an answer too). A redelivered command answers nothing - the
// first answer is already in the outbox.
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

        var payment = await repository.GetByOrderIdAsync(command.OrderId, cancellationToken);
        var refunded = payment is { NeedsRefund: true } ? payment : null;
        if (refunded is not null)
        {
            await provider.RefundAsync(refunded.OrderId, refunded.Amount, cancellationToken);
            refunded.MarkRefunded(timeProvider.GetUtcNow());
        }

        var now = timeProvider.GetUtcNow();
        repository.Enqueue(PaymentEvents.Refunded(command.OrderId, refunded, command.EventId, now), now);
        repository.MarkProcessed(command.EventId, now);
        await repository.SaveChangesAsync(cancellationToken);
        return refunded is null ? RefundPaymentOutcome.NothingToRefund : RefundPaymentOutcome.Refunded;
    }
}
