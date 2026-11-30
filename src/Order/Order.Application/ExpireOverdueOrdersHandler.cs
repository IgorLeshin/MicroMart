using Order.Domain;

namespace Order.Application;

// FR-ORD-07, docs/07 "Orchestration", timeouts: the orchestrator cancels
// sagas still waiting in Reserving/Charging past the deadline, with
// compensation. Each goes through the same runner as everything else: if a
// reply wins the race, the re-check makes the timeout a no-op. The deadline
// counts from the saga start - it bounds the whole saga, not each step.
// It also reports sagas stuck in Compensating for as long: those are not
// retried (nothing can undo an undo), only made visible.
public sealed class ExpireOverdueOrdersHandler(
    IOrderRepository repository, OrderTransitionRunner runner, TimeProvider timeProvider, SagaOptions options)
{
    // One sweep handles at most this many; the next sweep takes the rest.
    public const int BatchSize = 100;

    public async Task<ExpireOverdueResult> HandleAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = timeProvider.GetUtcNow() - options.Timeout;
        var overdue = await repository.ListOverdueAsync(cutoff, BatchSize, cancellationToken);

        var expired = 0;
        var failed = new List<Guid>();
        foreach (var orderId in overdue)
        {
            // Code + security review, step 5: one order that keeps failing
            // (it is first in every batch - oldest first) must not starve
            // the rest of the batch.
            try
            {
                if (await ExpireAsync(orderId, cancellationToken))
                {
                    expired++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed.Add(orderId);
            }
        }

        var stuck = await repository.ListStuckCompensationsAsync(cutoff, BatchSize, cancellationToken);
        return new ExpireOverdueResult(expired, failed, stuck);
    }

    private async Task<bool> ExpireAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync(
            orderId,
            sourceEventId: null,
            (order, saga, now) => SagaSteps.OnOrder(order, saga, o => o.Cancel(CancellationReason.Timeout), s => s.Cancel(now)),
            cancellationToken);
        return result.Status == TransitionStatus.Applied;
    }
}
