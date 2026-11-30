namespace Inventory.Application;

// FR-INV-02 compensation: release-reservation -> return a held reservation's
// units and answer reservation.released either way (docs/07 "Orchestration":
// the orchestrator ends the saga only when every compensation is confirmed,
// so "nothing to release" is an answer too). A redelivered command answers
// nothing - the first answer is already in the outbox.
public sealed class ReleaseReservationHandler(IReservationRepository repository, TimeProvider timeProvider)
{
    public async Task<ReleaseReservationOutcome> HandleAsync(ReleaseReservationCommand command, CancellationToken cancellationToken = default)
    {
        await using var transaction = await repository.BeginAsync(cancellationToken);
        if (await transaction.IsProcessedAsync(command.EventId, cancellationToken))
        {
            return ReleaseReservationOutcome.Duplicate;
        }

        var now = timeProvider.GetUtcNow();
        var outcome = ReleaseReservationOutcome.NothingToRelease;
        var reservation = await transaction.GetReservationAsync(command.OrderId, cancellationToken);
        if (reservation is not null)
        {
            var productIds = reservation.Items.Select(i => i.ProductId).ToList();
            var stocks = await transaction.LockStocksAsync(productIds, cancellationToken);
            if (reservation.Release(stocks, now))
            {
                outcome = ReleaseReservationOutcome.Released;
            }
        }

        transaction.Enqueue(InventoryEvents.ReservationReleased(command.OrderId, outcome, command.EventId, now), now);
        transaction.MarkProcessed(command.EventId, now);
        await transaction.CommitAsync(cancellationToken);
        return outcome;
    }
}
