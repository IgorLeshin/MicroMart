using Catalog.Domain;

namespace Catalog.Application.Categories;

public sealed class ListCategoriesHandler(ICategoryRepository repository)
{
    public Task<IReadOnlyList<Category>> HandleAsync(CancellationToken cancellationToken = default) =>
        repository.ListAllAsync(cancellationToken);
}
