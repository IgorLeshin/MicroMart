using Catalog.Domain;

namespace Catalog.Application.Products;

// Port (ADR-0017 dependency-inversion): implemented by Catalog.Infrastructure,
// called by the handlers below. Application never references Infrastructure.
public interface IProductRepository
{
    Task<ProductPage> ListAsync(int page, int pageSize, Guid? categoryId, CancellationToken cancellationToken);

    Task<Product?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    // Unlike ListAsync, deliberately not filtered to IsVisible - Basket/Order
    // need to know a product is hidden (FR-BSK-05), not have it silently
    // dropped like the public listing does. IDs with no match are just
    // absent from the result (ADR-0013), not an error.
    Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    // Return false, not throw, when the id doesn't exist: "hide a product
    // that isn't there" is a 404 for the caller to render, not an
    // exceptional condition for the repository to signal via a throw.
    Task<bool> HideAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> ShowAsync(Guid id, CancellationToken cancellationToken);

    // product.Id is already known (Product.Create generates it client-side),
    // so unlike HideAsync/ShowAsync there's nothing to return - the caller
    // already has the created Product to work with.
    Task AddAsync(Product product, CancellationToken cancellationToken);

    // Null, not throw, when the id doesn't exist - same "not found is a 404
    // to render" reasoning as HideAsync/ShowAsync above.
    Task<Product?> UpdateAsync(
        Guid id, string name, string description, Money price, string imageUrl, Guid categoryId, CancellationToken cancellationToken);
}
