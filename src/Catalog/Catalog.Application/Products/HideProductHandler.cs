namespace Catalog.Application.Products;

public sealed class HideProductHandler(IProductRepository repository)
{
    public Task<bool> HandleAsync(Guid id, CancellationToken cancellationToken = default) =>
        repository.HideAsync(id, cancellationToken);
}
