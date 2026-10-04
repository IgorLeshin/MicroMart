using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Tests;

public sealed class StockRepositoryTests : PostgresIntegrationTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 9, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SetAsync_WithNoExistingRecord_CreatesStock()
    {
        var productId = Guid.CreateVersion7();
        await using var context = CreateContext();
        var repository = new StockRepository(context);

        var stock = await repository.SetAsync(productId, 10, Now, CancellationToken.None);

        stock.Quantity.ShouldBe(10);
        await using var verifyContext = CreateContext();
        var persisted = await verifyContext.Stocks.SingleAsync(s => s.ProductId == productId);
        persisted.Quantity.ShouldBe(10);
        persisted.UpdatedAt.ShouldBe(Now);
    }

    // PUT sets an absolute level (inventory.openapi.yaml) - proves the
    // repository overwrites rather than adds to what is there.
    [Fact]
    public async Task SetAsync_WithExistingRecord_OverwritesAbsoluteQuantity()
    {
        var productId = Guid.CreateVersion7();
        await using var context = CreateContext();
        var repository = new StockRepository(context);
        await repository.SetAsync(productId, 10, Now, CancellationToken.None);

        await using var secondContext = CreateContext();
        var secondRepository = new StockRepository(secondContext);
        await secondRepository.SetAsync(productId, 3, Now.AddMinutes(5), CancellationToken.None);

        await using var verifyContext = CreateContext();
        var persisted = await verifyContext.Stocks.SingleAsync(s => s.ProductId == productId);
        persisted.Quantity.ShouldBe(3);
        persisted.UpdatedAt.ShouldBe(Now.AddMinutes(5));
    }

    [Fact]
    public async Task GetByProductIdAsync_WithUnknownProductId_ReturnsNull()
    {
        await using var context = CreateContext();
        var repository = new StockRepository(context);

        var result = await repository.GetByProductIdAsync(Guid.CreateVersion7(), CancellationToken.None);

        result.ShouldBeNull();
    }

    [Fact]
    public async Task GetByProductIdAsync_WithExistingRecord_ReturnsIt()
    {
        var productId = Guid.CreateVersion7();
        await using var context = CreateContext();
        var repository = new StockRepository(context);
        await repository.SetAsync(productId, 7, Now, CancellationToken.None);

        await using var verifyContext = CreateContext();
        var result = await new StockRepository(verifyContext).GetByProductIdAsync(productId, CancellationToken.None);

        result.ShouldNotBeNull();
        result.Quantity.ShouldBe(7);
    }

    // listStock: a product without a level is absent, not a zero.
    [Fact]
    public async Task GetByProductIdsAsync_ReturnsOnlyProductsThatHaveALevel()
    {
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var unknown = Guid.CreateVersion7();
        await using var context = CreateContext();
        var repository = new StockRepository(context);
        await repository.SetAsync(first, 7, Now, CancellationToken.None);
        await repository.SetAsync(second, 0, Now, CancellationToken.None);

        await using var verifyContext = CreateContext();
        var result = await new StockRepository(verifyContext)
            .GetByProductIdsAsync([first, second, unknown], CancellationToken.None);

        result.Select(s => (s.ProductId, s.Quantity)).OrderBy(s => s.Quantity)
            .ShouldBe([(second, 0), (first, 7)]);
    }
}
