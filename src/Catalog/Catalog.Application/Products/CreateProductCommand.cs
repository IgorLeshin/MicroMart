namespace Catalog.Application.Products;

public sealed record CreateProductCommand(
    string Name, string Description, decimal PriceAmount, string PriceCurrency, string ImageUrl, Guid CategoryId);
