using System.Collections.Concurrent;
using System.Diagnostics;
using Payment.Domain;

namespace Payment.Infrastructure.Provider;

// In-process fake provider (FR-PAY-01). Each call reads the current settings,
// so a switch applies from the next attempt on.
// Idempotency like a real provider's: the final answer (approved/declined)
// is remembered per key and returned again for a repeated charge - a
// redelivered order.confirmed after a consumer failure between the call and
// the commit does not charge twice (docs/07). Only within one process
// lifetime: after a pod restart the fake decides afresh, which a real
// provider (durable keys) would not. Transient failures and timeouts are not
// answers and are not remembered. Keyed by orderId alone (a real provider
// would also reject the same key with a different amount). In memory,
// unbounded: fine for a fake that lives as long as one local test session.
// Refunds always succeed, in every mode (docs/07).
public sealed class FakePaymentProviderClient(FakeProviderSettingsStore settings, Func<double> nextRandom) : IPaymentProviderClient
{
    private readonly ConcurrentDictionary<Guid, bool> _answers = new();

    public async Task<bool> ChargeAsync(Guid idempotencyKey, Money amount, CancellationToken cancellationToken)
    {
        if (_answers.TryGetValue(idempotencyKey, out var earlier))
        {
            return earlier;
        }

        var approved = await DecideAsync(settings.Current, cancellationToken);
        return _answers.GetOrAdd(idempotencyKey, approved);
    }

    public Task RefundAsync(Guid idempotencyKey, Money amount, CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task<bool> DecideAsync(FakeProviderSettings current, CancellationToken cancellationToken)
    {
        switch (current.Mode)
        {
            case FakeProviderMode.Succeed:
                return true;
            case FakeProviderMode.Decline:
                return false;
            case FakeProviderMode.Timeout:
                // Never answers: only cancellation (Polly's attempt timeout,
                // or shutdown) ends the wait.
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new UnreachableException();
            case FakeProviderMode.Random:
                if (nextRandom() < current.FailureRate)
                {
                    throw new PaymentProviderUnavailableException("Fake provider: random transient failure.");
                }

                return true;
            default:
                throw new InvalidOperationException($"Unknown fake provider mode {current.Mode}.");
        }
    }
}
