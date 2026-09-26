namespace Catalog.Application.Products;

public sealed record BatchGetProductsQuery(IReadOnlyList<Guid> ProductIds);
