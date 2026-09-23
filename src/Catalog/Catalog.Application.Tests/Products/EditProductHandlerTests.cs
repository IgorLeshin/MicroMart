using Catalog.Application.Products;
using Catalog.Domain;

namespace Catalog.Application.Tests.Products;

public class EditProductHandlerTests
{
    [Fact]
    public async Task HandleAsync_WithExistingId_ReturnsUpdatedProductFromRepository()
    {
        var repository = Substitute.For<IProductRepository>();
        var id = Guid.CreateVersion7();
        var command = new EditProductCommand("Big Mug", "A bigger mug.", 19.99m, "USD", "https://example.test/big-mug.png", Guid.CreateVersion7());
        var updated = Product.FromExisting(
            id, command.Name, command.Description, Money.Create(command.PriceAmount, command.PriceCurrency), command.ImageUrl, command.CategoryId, isVisible: true);
        repository
            .UpdateAsync(id, command.Name, command.Description, Arg.Any<Money>(), command.ImageUrl, command.CategoryId, Arg.Any<CancellationToken>())
            .Returns(updated);

        var handler = new EditProductHandler(repository);
        var result = await handler.HandleAsync(id, command);

        result.ShouldBe(updated);
    }

    [Fact]
    public async Task HandleAsync_WithUnknownId_ReturnsNull()
    {
        var repository = Substitute.For<IProductRepository>();
        var id = Guid.CreateVersion7();
        var command = new EditProductCommand("Mug", "A mug.", 9.99m, "EUR", "https://example.test/mug.png", Guid.CreateVersion7());
        repository
            .UpdateAsync(id, command.Name, command.Description, Arg.Any<Money>(), command.ImageUrl, command.CategoryId, Arg.Any<CancellationToken>())
            .Returns((Product?)null);

        var handler = new EditProductHandler(repository);
        var result = await handler.HandleAsync(id, command);

        result.ShouldBeNull();
    }
}
