namespace Catalog.Api.Products;

public sealed record ProductPageDto(IReadOnlyList<ProductDto> Items, int Page, int PageSize, int Total);
