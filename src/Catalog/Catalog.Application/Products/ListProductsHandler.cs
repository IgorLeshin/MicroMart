namespace Catalog.Application.Products;

public sealed class ListProductsHandler(IProductRepository repository)
{
    public Task<ProductPage> HandleAsync(ListProductsQuery query, CancellationToken cancellationToken = default) =>
        repository.ListAsync(query.Page, query.PageSize, query.CategoryId, cancellationToken);
}
