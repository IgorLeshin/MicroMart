using Catalog.Application.Products;
using Catalog.Domain;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Infrastructure;

public sealed class ProductRepository(CatalogDbContext context) : IProductRepository
{
    public async Task<ProductPage> ListAsync(int page, int pageSize, Guid? categoryId, CancellationToken cancellationToken)
    {
        // Defense in depth: ListProductsQueryValidator already enforces these bounds,
        // but that validator is invoked explicitly by the Api endpoint (no MediatR
        // pipeline, ADR-0017), so nothing here guarantees this is the only caller.
        if (page < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(page), page, "Page must be at least 1.");
        }

        if (pageSize < PaginationLimits.MinPageSize || pageSize > PaginationLimits.MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageSize), pageSize, $"PageSize must be between {PaginationLimits.MinPageSize} and {PaginationLimits.MaxPageSize}.");
        }

        // (page - 1) * pageSize as plain int arithmetic can overflow for a large
        // enough page; compute in long first and reject before casting back to int.
        var skip = (long)(page - 1) * pageSize;
        if (skip > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(page), page, "Page is too large for the given pageSize.");
        }

        // Public browsing surface (FR-CAT-01): hidden products (FR-CAT-03)
        // never appear here, admin or not - there's no separate admin
        // listing yet. GetByIdAsync below is deliberately not filtered, so
        // an admin can still look a hidden product up directly by id.
        var query = context.Products.AsNoTracking().Where(p => p.IsVisible);
        if (categoryId is not null)
        {
            query = query.Where(p => p.CategoryId == categoryId);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(p => p.Name)
            .Skip((int)skip)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new ProductPage(items, page, pageSize, total);
    }

    public Task<Product?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        context.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await context.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken);

    public Task<bool> HideAsync(Guid id, CancellationToken cancellationToken) =>
        SetVisibilityAsync(id, visible: false, cancellationToken);

    public Task<bool> ShowAsync(Guid id, CancellationToken cancellationToken) =>
        SetVisibilityAsync(id, visible: true, cancellationToken);

    public async Task AddAsync(Product product, CancellationToken cancellationToken)
    {
        context.Products.Add(product);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<Product?> UpdateAsync(
        Guid id, string name, string description, Money price, string imageUrl, Guid categoryId, CancellationToken cancellationToken)
    {
        // Tracked, not AsNoTracking - same reason as SetVisibilityAsync below:
        // Edit mutates the loaded instance in place.
        var product = await context.Products.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
        {
            return null;
        }

        product.Edit(name, description, price, imageUrl, categoryId);
        await context.SaveChangesAsync(cancellationToken);
        return product;
    }

    private async Task<bool> SetVisibilityAsync(Guid id, bool visible, CancellationToken cancellationToken)
    {
        // Tracked, not AsNoTracking: Hide/Show mutate the loaded instance in
        // place, and SaveChangesAsync needs the change tracker to see it.
        var product = await context.Products.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
        {
            return false;
        }

        if (visible)
        {
            product.Show();
        }
        else
        {
            product.Hide();
        }

        await context.SaveChangesAsync(cancellationToken);
        return true;
    }
}
