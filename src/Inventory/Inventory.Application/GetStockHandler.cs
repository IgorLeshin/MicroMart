using Inventory.Domain;

namespace Inventory.Application;

public sealed class GetStockHandler(IStockRepository repository)
{
    public Task<Stock?> HandleAsync(Guid productId, CancellationToken cancellationToken = default) =>
        repository.GetByProductIdAsync(productId, cancellationToken);
}
