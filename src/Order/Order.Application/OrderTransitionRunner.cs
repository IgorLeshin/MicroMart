using Order.Domain;

namespace Order.Application;

// The one place every saga transition of an order goes through (docs/07):
// dedupe by the triggering eventId, load the order for update, apply the
// domain transition, and save the new status, the follow-up event (only
// when the status actually changed) and the processed eventId in one
// transaction. On a concurrency conflict it starts over from a fresh read,
// so the loser re-checks the status instead of overwriting the winner.
public sealed class OrderTransitionRunner(IOrderRepository repository, TimeProvider timeProvider)
{
    public const int MaxAttempts = 3;

    public async Task<TransitionResult> RunAsync(
        Guid orderId,
        Guid? sourceEventId,
        Func<CustomerOrder, TransitionOutcome> transition,
        Func<CustomerOrder, DateTimeOffset, PendingEvent>? eventWhenApplied,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await RunOnceAsync(orderId, sourceEventId, transition, eventWhenApplied, cancellationToken);
            }
            catch (OrderConcurrencyException) when (attempt < MaxAttempts)
            {
                // Another writer won; the next attempt reads its result.
            }
        }
    }

    private async Task<TransitionResult> RunOnceAsync(
        Guid orderId,
        Guid? sourceEventId,
        Func<CustomerOrder, TransitionOutcome> transition,
        Func<CustomerOrder, DateTimeOffset, PendingEvent>? eventWhenApplied,
        CancellationToken cancellationToken)
    {
        if (sourceEventId is { } eventId && await repository.IsProcessedAsync(eventId, cancellationToken))
        {
            return TransitionResult.Duplicate;
        }

        var now = timeProvider.GetUtcNow();
        var order = await repository.GetForUpdateAsync(orderId, cancellationToken);
        if (order is null)
        {
            // An event about an order this service does not have: nothing to
            // do, but it is recorded so a redelivery is not re-examined.
            if (sourceEventId is not null)
            {
                await repository.SaveTransitionAsync(null, sourceEventId, now, cancellationToken);
            }

            return TransitionResult.NotFound;
        }

        var outcome = transition(order);
        var pendingEvent = outcome == TransitionOutcome.Applied ? eventWhenApplied?.Invoke(order, now) : null;
        if (outcome == TransitionOutcome.Applied || sourceEventId is not null)
        {
            await repository.SaveTransitionAsync(pendingEvent, sourceEventId, now, cancellationToken);
        }

        return new TransitionResult(ToStatus(outcome), order);
    }

    private static TransitionStatus ToStatus(TransitionOutcome outcome) => outcome switch
    {
        TransitionOutcome.Applied => TransitionStatus.Applied,
        TransitionOutcome.AlreadyInState => TransitionStatus.AlreadyInState,
        _ => TransitionStatus.NotAllowed,
    };
}
