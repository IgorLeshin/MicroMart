namespace Catalog.Api.Products;

public sealed record ProductDto(Guid Id, string Name, string Description, MoneyDto Price, string ImageUrl, Guid CategoryId, bool IsVisible);
