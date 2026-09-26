namespace Catalog.Api.Products;

public sealed record BatchGetProductsRequestDto(IReadOnlyList<Guid>? ProductIds);
