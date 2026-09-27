namespace Inventory.Application;

// FR-INV-04: thin pass-through to the repository (same shape as
// SetStockHandler) - all the atomicity/idempotency logic lives in
// IStockRepository.ApplyOrderCreatedAsync because it has to be one
// transaction; this handler only supplies "now".
public sealed class ApplyOrderCreatedHandler(IStockRepository repository, TimeProvider timeProvider)
{
    public Task<ApplyOrderCreatedResult> HandleAsync(ApplyOrderCreatedCommand command, CancellationToken cancellationToken = default) =>
        repository.ApplyOrderCreatedAsync(command.EventId, command.Items, timeProvider.GetUtcNow(), cancellationToken);
}
