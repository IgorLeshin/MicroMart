using Order.Domain;

namespace Order.Application;

// FR-ORD-07, docs/07 timeouts section: choreography has no coordinator to
// notice that Inventory or Payment never answered, so Order - the owner of
// the order - runs the deadline. Each overdue order goes through the same
// runner as everything else: if a reservation or payment event wins the
// race, the domain re-check makes the timeout a no-op. The deadline counts
// from CreatedAt: it bounds the whole saga, not each status (docs/07).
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

        return new ExpireOverdueResult(expired, failed);
    }

    private async Task<bool> ExpireAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync(
            orderId,
            sourceEventId: null,
            order => order.Cancel(CancellationReason.Timeout),
            (order, now) => OrderEvents.Cancelled(order, causationId: null, now),
            cancellationToken);
        return result.Status == TransitionStatus.Applied;
    }
}
