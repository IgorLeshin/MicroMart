using Payment.Domain;

namespace Payment.Application;

// FR-PAY-01: order.confirmed -> charge once per order, then tell Order how it
// went (docs/07). The provider call sits between the reads and the single
// save, outside any database transaction: with Polly's retries it can take
// ~35 s, and nothing here needs a lock held for that long.
public sealed class ChargePaymentHandler(IPaymentRepository repository, IPaymentProvider provider, TimeProvider timeProvider)
{
    public async Task<ChargePaymentOutcome> HandleAsync(ChargePaymentCommand command, CancellationToken cancellationToken = default)
    {
        if (await repository.IsProcessedAsync(command.EventId, cancellationToken))
        {
            return ChargePaymentOutcome.Duplicate;
        }

        if (await repository.GetByOrderIdAsync(command.OrderId, cancellationToken) is not null)
        {
            repository.MarkProcessed(command.EventId, timeProvider.GetUtcNow());
            await repository.SaveChangesAsync(cancellationToken);
            return ChargePaymentOutcome.AlreadyCharged;
        }

        var outcome = await provider.ChargeAsync(command.OrderId, command.Amount, cancellationToken);

        // After the call, not before: the charge happened when the provider
        // answered, possibly many seconds after the event arrived.
        var now = timeProvider.GetUtcNow();
        var payment = ToPayment(command, outcome, now);
        repository.Add(payment);
        repository.Enqueue(PaymentEvents.For(payment, command.EventId, now), now);
        repository.MarkProcessed(command.EventId, now);
        await repository.SaveChangesAsync(cancellationToken);

        return payment.Status == PaymentStatus.Succeeded ? ChargePaymentOutcome.Succeeded : ChargePaymentOutcome.Failed;
    }

    private static OrderPayment ToPayment(ChargePaymentCommand command, ChargeOutcome outcome, DateTimeOffset now) => outcome switch
    {
        ChargeOutcome.Approved => OrderPayment.Succeeded(command.OrderId, command.Amount, now),
        ChargeOutcome.Declined => OrderPayment.Failed(command.OrderId, command.Amount, PaymentFailureReason.Declined, now),
        ChargeOutcome.ProviderTimeout => OrderPayment.Failed(command.OrderId, command.Amount, PaymentFailureReason.ProviderTimeout, now),
        ChargeOutcome.ProviderError => OrderPayment.Failed(command.OrderId, command.Amount, PaymentFailureReason.ProviderError, now),
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown charge outcome."),
    };
}
