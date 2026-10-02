using Payment.Domain;
using Payment.Infrastructure.Provider;

namespace Payment.Infrastructure.Tests;

// Plays one scripted step per call - approve, decline, transient failure,
// or hang until cancelled - and counts calls, so a test sees exactly how
// many attempts Polly made.
internal sealed class ScriptedProviderClient(params ScriptedProviderClient.Step[] script) : IPaymentProviderClient
{
    public enum Step
    {
        Approve,
        Decline,
        Fail,
        Hang,
    }

    public int Calls { get; private set; }

    public async Task<bool> ChargeAsync(Guid idempotencyKey, Money amount, CancellationToken cancellationToken) =>
        await PlayAsync(cancellationToken);

    public async Task RefundAsync(Guid idempotencyKey, Money amount, CancellationToken cancellationToken) =>
        await PlayAsync(cancellationToken);

    private async Task<bool> PlayAsync(CancellationToken cancellationToken)
    {
        var step = script[Math.Min(Calls, script.Length - 1)];
        Calls++;
        switch (step)
        {
            case Step.Approve:
                return true;
            case Step.Decline:
                return false;
            case Step.Fail:
                throw new PaymentProviderUnavailableException("scripted failure");
            case Step.Hang:
            default:
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return true;
        }
    }
}
