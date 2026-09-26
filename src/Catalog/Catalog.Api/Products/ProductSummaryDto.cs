namespace Catalog.Api.Products;

public sealed record ProductSummaryDto(Guid Id, string Name, MoneyDto Price, bool IsVisible);
