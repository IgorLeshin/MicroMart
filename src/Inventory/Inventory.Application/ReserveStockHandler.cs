using Inventory.Domain;

namespace Inventory.Application;

// FR-INV-02/03: order.created -> reserve all items or none, and tell Order
// which it was. The all-or-nothing rule lives in Reservation.TryReserve; this
// handler owns the transaction around it.
public sealed class ReserveStockHandler(IReservationRepository repository, TimeProvider timeProvider)
{
    public async Task<ReserveStockOutcome> HandleAsync(ReserveStockCommand command, CancellationToken cancellationToken = default)
    {
        await using var transaction = await repository.BeginAsync(cancellationToken);
        if (await transaction.IsProcessedAsync(command.EventId, cancellationToken))
        {
            return ReserveStockOutcome.Duplicate;
        }

        var now = timeProvider.GetUtcNow();
        var outcome = await ReserveAsync(transaction, command, now, cancellationToken);

        transaction.MarkProcessed(command.EventId, now);
        await transaction.CommitAsync(cancellationToken);
        return outcome;
    }

    private static async Task<ReserveStockOutcome> ReserveAsync(
        IReservationTransaction transaction, ReserveStockCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await transaction.GetReservationAsync(command.OrderId, cancellationToken) is not null)
        {
            return ReserveStockOutcome.AlreadyReserved;
        }

        var productIds = command.Items.Select(i => i.ProductId).Distinct().ToList();
        var stocks = await transaction.LockStocksAsync(productIds, cancellationToken);
        var attempt = Reservation.TryReserve(command.OrderId, command.Items, stocks, now);

        if (attempt.Reservation is { } reservation)
        {
            transaction.AddReservation(reservation);
            transaction.Enqueue(InventoryEvents.ReservationCreated(reservation, command.EventId, now), now);
            return ReserveStockOutcome.Reserved;
        }

        transaction.Enqueue(InventoryEvents.ReservationRejected(command.OrderId, attempt.Shortages, command.EventId, now), now);
        return ReserveStockOutcome.Rejected;
    }
}
