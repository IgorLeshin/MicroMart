using Catalog.Domain;

namespace Catalog.Application.Products;

public sealed class BatchGetProductsHandler(IProductRepository repository)
{
    public Task<IReadOnlyList<Product>> HandleAsync(BatchGetProductsQuery query, CancellationToken cancellationToken = default) =>
        repository.GetByIdsAsync(query.ProductIds, cancellationToken);
}
