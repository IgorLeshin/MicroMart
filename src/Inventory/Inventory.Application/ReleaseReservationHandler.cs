namespace Inventory.Application;

// FR-INV-02 compensation: order.cancelled -> return a held reservation's
// units. Nothing is published - reservation.released has no consumer (docs/07,
// YAGNI); the result is visible through GET /reservations/{orderId}.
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

        transaction.MarkProcessed(command.EventId, now);
        await transaction.CommitAsync(cancellationToken);
        return outcome;
    }
}
