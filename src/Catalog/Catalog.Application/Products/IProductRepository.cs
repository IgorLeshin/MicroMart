using Catalog.Domain;

namespace Catalog.Application.Products;

// Port (ADR-0017 dependency-inversion): implemented by Catalog.Infrastructure,
// called by the handlers below. Application never references Infrastructure.
public interface IProductRepository
{
    Task<ProductPage> ListAsync(int page, int pageSize, Guid? categoryId, CancellationToken cancellationToken);

    Task<Product?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    // Return false, not throw, when the id doesn't exist: "hide a product
    // that isn't there" is a 404 for the caller to render, not an
    // exceptional condition for the repository to signal via a throw.
    Task<bool> HideAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> ShowAsync(Guid id, CancellationToken cancellationToken);
}
