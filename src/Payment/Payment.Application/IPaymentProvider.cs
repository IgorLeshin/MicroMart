using Payment.Domain;

namespace Payment.Application;

// Port to the payment provider (FR-PAY-01). The implementation owns the
// resilience policy (Polly in Payment.Infrastructure), so the handlers only
// see final outcomes. orderId is the idempotency key for both calls: a
// redelivered event after a crash between the call and the commit, or a
// Polly retry after a timeout, must not charge or refund twice (docs/07).
public interface IPaymentProvider
{
    // Declines and exhausted retries are outcomes, not exceptions. Throws
    // only when cancelled (service shutdown) - then nothing is recorded and
    // the message is redelivered.
    Task<ChargeOutcome> ChargeAsync(Guid orderId, Money amount, CancellationToken cancellationToken);

    // Throws when the money could not be returned after retries: the consumer
    // retries the message, then sends it to the DLQ, where it is visible.
    Task RefundAsync(Guid orderId, Money amount, CancellationToken cancellationToken);
}
