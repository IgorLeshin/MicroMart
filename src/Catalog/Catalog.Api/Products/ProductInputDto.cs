namespace Catalog.Api.Products;

// Body shape for createProduct/updateProduct (contract's ProductInput) - the
// same shape both operations use, matching how the contract treats them as
// separate operations rather than a shared request type in code.
public sealed record ProductInputDto(string Name, string Description, MoneyDto Price, string ImageUrl, Guid CategoryId);
