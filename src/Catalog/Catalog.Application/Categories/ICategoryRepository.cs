using Catalog.Domain;

namespace Catalog.Application.Categories;

public interface ICategoryRepository
{
    Task<IReadOnlyList<Category>> ListAllAsync(CancellationToken cancellationToken);

    // Backs CreateProductCommandValidator/EditProductCommandValidator's
    // categoryId check (FR-CAT-03): a product must reference a real category.
    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);
}
