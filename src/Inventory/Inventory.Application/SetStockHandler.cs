using Inventory.Domain;

namespace Inventory.Application;

public sealed class SetStockHandler(IStockRepository repository, TimeProvider timeProvider)
{
    public Task<Stock> HandleAsync(Guid productId, SetStockCommand command, CancellationToken cancellationToken = default) =>
        repository.SetAsync(productId, command.Quantity, timeProvider.GetUtcNow(), cancellationToken);
}
