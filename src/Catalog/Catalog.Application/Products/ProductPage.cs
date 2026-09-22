using Catalog.Domain;

namespace Catalog.Application.Products;

public sealed record ProductPage(IReadOnlyList<Product> Items, int Page, int PageSize, int Total);
