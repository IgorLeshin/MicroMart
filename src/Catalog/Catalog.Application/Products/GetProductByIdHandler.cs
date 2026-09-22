using Catalog.Domain;

namespace Catalog.Application.Products;

public sealed class GetProductByIdHandler(IProductRepository repository)
{
    public Task<Product?> HandleAsync(Guid id, CancellationToken cancellationToken = default) =>
        repository.GetByIdAsync(id, cancellationToken);
}
