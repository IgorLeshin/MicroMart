using Catalog.Domain;

namespace Catalog.Application.Products;

// Port (ADR-0017 dependency-inversion): implemented by Catalog.Infrastructure,
// called by the handlers below. Application never references Infrastructure.
public interface IProductRepository
{
    Task<ProductPage> ListAsync(int page, int pageSize, Guid? categoryId, CancellationToken cancellationToken);

    Task<Product?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
}
