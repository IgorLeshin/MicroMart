using Catalog.Application.Products;
using Catalog.Domain;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Infrastructure;

public sealed class ProductRepository(CatalogDbContext context) : IProductRepository
{
    public async Task<ProductPage> ListAsync(int page, int pageSize, Guid? categoryId, CancellationToken cancellationToken)
    {
        var query = context.Products.AsNoTracking();
        if (categoryId is not null)
        {
            query = query.Where(p => p.CategoryId == categoryId);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(p => p.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new ProductPage(items, page, pageSize, total);
    }

    public Task<Product?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        context.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
}
