using Payment.Domain;

namespace Payment.Infrastructure.Provider;

// What a real provider SDK looks like from here: one remote call per method,
// no retries, an idempotency key on every call. ResilientPaymentProvider adds
// Polly on top and turns exceptions into outcomes for the Application layer.
public interface IPaymentProviderClient
{
    // True when approved, false when declined (a final answer). Throws
    // PaymentProviderUnavailableException for a transient failure; a hang
    // ends only by cancellation (Polly's per-attempt timeout).
    Task<bool> ChargeAsync(Guid idempotencyKey, Money amount, CancellationToken cancellationToken);

    Task RefundAsync(Guid idempotencyKey, Money amount, CancellationToken cancellationToken);
}
