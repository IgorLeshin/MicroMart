using Catalog.Domain;

namespace Catalog.Application.Products;

public sealed class EditProductHandler(IProductRepository repository)
{
    public Task<Product?> HandleAsync(Guid id, EditProductCommand command, CancellationToken cancellationToken = default) =>
        repository.UpdateAsync(
            id, command.Name, command.Description, Money.Create(command.PriceAmount, command.PriceCurrency), command.ImageUrl,
            command.CategoryId, cancellationToken);
}
