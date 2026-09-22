using Catalog.Application.Categories;
using Catalog.Domain;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Infrastructure;

public sealed class CategoryRepository(CatalogDbContext context) : ICategoryRepository
{
    public async Task<IReadOnlyList<Category>> ListAllAsync(CancellationToken cancellationToken) =>
        await context.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync(cancellationToken);
}
