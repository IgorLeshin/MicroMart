using Catalog.Domain;

namespace Catalog.Application.Categories;

public interface ICategoryRepository
{
    Task<IReadOnlyList<Category>> ListAllAsync(CancellationToken cancellationToken);
}
