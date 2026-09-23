using Catalog.Domain;

namespace Catalog.Application.Products;

public sealed class CreateProductHandler(IProductRepository repository)
{
    public async Task<Product> HandleAsync(CreateProductCommand command, CancellationToken cancellationToken = default)
    {
        var product = Product.Create(
            command.Name, command.Description, Money.Create(command.PriceAmount, command.PriceCurrency), command.ImageUrl, command.CategoryId);
        await repository.AddAsync(product, cancellationToken);
        return product;
    }
}
