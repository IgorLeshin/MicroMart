namespace Catalog.Application.Products;

public sealed class ShowProductHandler(IProductRepository repository)
{
    public Task<bool> HandleAsync(Guid id, CancellationToken cancellationToken = default) =>
        repository.ShowAsync(id, cancellationToken);
}
