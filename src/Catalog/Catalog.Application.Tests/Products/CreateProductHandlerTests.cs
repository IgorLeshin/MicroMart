using Catalog.Application.Products;
using Catalog.Domain;

namespace Catalog.Application.Tests.Products;

public class CreateProductHandlerTests
{
    [Fact]
    public async Task HandleAsync_WithValidCommand_PassesCreatedProductToRepository()
    {
        var repository = Substitute.For<IProductRepository>();
        var handler = new CreateProductHandler(repository);
        var command = new CreateProductCommand("Mug", "A mug.", 9.99m, "EUR", "https://example.test/mug.png", Guid.CreateVersion7());

        var result = await handler.HandleAsync(command);

        result.Name.ShouldBe("Mug");
        result.Price.Amount.ShouldBe(9.99m);
        result.IsVisible.ShouldBeTrue();
        await repository.Received(1).AddAsync(result, Arg.Any<CancellationToken>());
    }
}
