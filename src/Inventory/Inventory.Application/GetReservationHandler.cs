using Inventory.Domain;

namespace Inventory.Application;

public sealed class GetReservationHandler(IReservationRepository repository)
{
    public Task<Reservation?> HandleAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        repository.GetByOrderIdAsync(orderId, cancellationToken);
}
