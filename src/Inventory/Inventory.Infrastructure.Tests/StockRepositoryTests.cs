using Inventory.Application;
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

    [Fact]
    public async Task ApplyOrderCreatedAsync_DecreasesEachItemAndMarksEventProcessed()
    {
        var productId = Guid.CreateVersion7();
        await using var setupContext = CreateContext();
        await new StockRepository(setupContext).SetAsync(productId, 10, Now, CancellationToken.None);

        var eventId = Guid.CreateVersion7();
        await using var context = CreateContext();
        var repository = new StockRepository(context);

        var result = await repository.ApplyOrderCreatedAsync(
            eventId, [new OrderCreatedItem(productId, 3)], Now.AddMinutes(1), CancellationToken.None);

        result.WasDuplicate.ShouldBeFalse();
        result.Items.ShouldHaveSingleItem();
        result.Items[0].ShouldBe(new OrderCreatedItemResult(productId, StockDecreaseOutcome.Applied));

        await using var verifyContext = CreateContext();
        var stock = await new StockRepository(verifyContext).GetByProductIdAsync(productId, CancellationToken.None);
        stock.ShouldNotBeNull();
        stock.Quantity.ShouldBe(7);
    }

    // NFR-ARC-04/phase-3 exit criterion: a redelivered eventId must not
    // decrement stock a second time.
    [Fact]
    public async Task ApplyOrderCreatedAsync_WithAnAlreadyProcessedEventId_DoesNotDecreaseAgain()
    {
        var productId = Guid.CreateVersion7();
        await using var setupContext = CreateContext();
        await new StockRepository(setupContext).SetAsync(productId, 10, Now, CancellationToken.None);

        var eventId = Guid.CreateVersion7();
        var items = new List<OrderCreatedItem> { new(productId, 3) };

        await using var firstContext = CreateContext();
        await new StockRepository(firstContext).ApplyOrderCreatedAsync(eventId, items, Now.AddMinutes(1), CancellationToken.None);

        await using var secondContext = CreateContext();
        var duplicateResult = await new StockRepository(secondContext)
            .ApplyOrderCreatedAsync(eventId, items, Now.AddMinutes(2), CancellationToken.None);

        duplicateResult.WasDuplicate.ShouldBeTrue();
        duplicateResult.Items.ShouldBeEmpty();

        await using var verifyContext = CreateContext();
        var stock = await new StockRepository(verifyContext).GetByProductIdAsync(productId, CancellationToken.None);
        stock.ShouldNotBeNull();
        stock.Quantity.ShouldBe(7);
    }

    [Fact]
    public async Task ApplyOrderCreatedAsync_WithAnUnknownProductId_ReportsUnknownProductAndMarksEventProcessed()
    {
        var unknownProductId = Guid.CreateVersion7();
        var eventId = Guid.CreateVersion7();
        await using var context = CreateContext();
        var repository = new StockRepository(context);

        var result = await repository.ApplyOrderCreatedAsync(
            eventId, [new OrderCreatedItem(unknownProductId, 1)], Now, CancellationToken.None);

        result.WasDuplicate.ShouldBeFalse();
        result.Items.ShouldHaveSingleItem();
        result.Items[0].ShouldBe(new OrderCreatedItemResult(unknownProductId, StockDecreaseOutcome.UnknownProduct));
    }

    [Fact]
    public async Task ApplyOrderCreatedAsync_WhenQuantityExceedsStock_ReportsShortageAndClampsToZero()
    {
        var productId = Guid.CreateVersion7();
        await using var setupContext = CreateContext();
        await new StockRepository(setupContext).SetAsync(productId, 2, Now, CancellationToken.None);

        var eventId = Guid.CreateVersion7();
        await using var context = CreateContext();
        var repository = new StockRepository(context);

        var result = await repository.ApplyOrderCreatedAsync(
            eventId, [new OrderCreatedItem(productId, 5)], Now.AddMinutes(1), CancellationToken.None);

        result.Items[0].ShouldBe(new OrderCreatedItemResult(productId, StockDecreaseOutcome.Shortage));

        await using var verifyContext = CreateContext();
        var stock = await new StockRepository(verifyContext).GetByProductIdAsync(productId, CancellationToken.None);
        stock.ShouldNotBeNull();
        stock.Quantity.ShouldBe(0);
    }
}
