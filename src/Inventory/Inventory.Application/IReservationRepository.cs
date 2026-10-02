using Inventory.Domain;

namespace Inventory.Application;

// Port (ADR-0017 dependency-inversion): implemented by Inventory.Infrastructure.
public interface IReservationRepository
{
    // Read-only view for GET /reservations/{orderId}; null when Inventory
    // never reserved anything for the order (inventory.openapi.yaml).
    Task<Reservation?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken);

    Task<IReservationTransaction> BeginAsync(CancellationToken cancellationToken);
}
