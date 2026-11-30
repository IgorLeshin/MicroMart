using Order.Domain;

namespace Order.Application;

// The one place every saga transition goes through (docs/07 "Orchestration"):
// dedupe by the triggering eventId, load the order and its saga for update,
// apply the step, and save both, the commands it asks for (only when it was
// Applied) and the processed eventId in one transaction. On a concurrency
// conflict it starts over from a fresh read, so the loser re-checks the
// state instead of overwriting the winner.
public sealed class OrderTransitionRunner(IOrderRepository repository, TimeProvider timeProvider)
{
    public const int MaxAttempts = 3;

    // sourceEventId is the reply that triggered the step, or null for HTTP
    // and the deadline timer - it also becomes the causationId of the
    // commands (docs/07 "Commands and replies").
    public async Task<TransitionResult> RunAsync(
        Guid orderId,
        Guid? sourceEventId,
        Func<CustomerOrder, OrderSaga?, DateTimeOffset, StepResult> step,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await RunOnceAsync(orderId, sourceEventId, step, cancellationToken);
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
        Func<CustomerOrder, OrderSaga?, DateTimeOffset, StepResult> step,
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
            // A reply about an order this service does not have: nothing to
            // do, but it is recorded so a redelivery is not re-examined.
            if (sourceEventId is not null)
            {
                await repository.SaveTransitionAsync([], sourceEventId, now, cancellationToken);
            }

            return TransitionResult.NotFound;
        }

        var saga = await repository.GetSagaForUpdateAsync(orderId, cancellationToken);
        var result = step(order, saga, now);
        var applied = result.Outcome == TransitionOutcome.Applied;
        if (applied || sourceEventId is not null)
        {
            var commands = applied
                ? result.Commands.Select(c => OrderCommands.Build(c, order, sourceEventId, now)).ToList()
                : [];
            await repository.SaveTransitionAsync(commands, sourceEventId, now, cancellationToken);
        }

        return new TransitionResult(ToStatus(result.Outcome), order, saga);
    }

    private static TransitionStatus ToStatus(TransitionOutcome outcome) => outcome switch
    {
        TransitionOutcome.Applied => TransitionStatus.Applied,
        TransitionOutcome.AlreadyInState => TransitionStatus.AlreadyInState,
        _ => TransitionStatus.NotAllowed,
    };
}
