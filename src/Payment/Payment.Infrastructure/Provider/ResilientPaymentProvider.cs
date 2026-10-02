using Payment.Application;
using Payment.Domain;
using Polly;
using Polly.Timeout;

namespace Payment.Infrastructure.Provider;

// IPaymentProvider for the Application layer: the provider client behind
// Polly, with what is left after the retries turned into an outcome.
// Retrying a timed-out charge is safe only because every attempt carries the
// same idempotency key (the orderId) - docs/07.
public sealed class ResilientPaymentProvider(IPaymentProviderClient client, ResiliencePipeline pipeline) : IPaymentProvider
{
    public async Task<ChargeOutcome> ChargeAsync(Guid orderId, Money amount, CancellationToken cancellationToken)
    {
        try
        {
            var approved = await pipeline.ExecuteAsync(
                async token => await client.ChargeAsync(orderId, amount, token), cancellationToken);
            return approved ? ChargeOutcome.Approved : ChargeOutcome.Declined;
        }
        catch (TimeoutRejectedException)
        {
            return ChargeOutcome.ProviderTimeout;
        }
        catch (PaymentProviderUnavailableException)
        {
            return ChargeOutcome.ProviderError;
        }

        // OperationCanceledException from cancellationToken (shutdown) is not
        // caught: nothing is recorded and the message is redelivered.
    }

    // No outcome to map: a refund that still fails after the retries throws,
    // and the consumer retries the message, then sends it to the DLQ.
    public async Task RefundAsync(Guid orderId, Money amount, CancellationToken cancellationToken) =>
        await pipeline.ExecuteAsync(
            async token => await client.RefundAsync(orderId, amount, token), cancellationToken);
}
