using Microsoft.EntityFrameworkCore;

namespace Catalog.Infrastructure.Tests;

public sealed class CatalogSeederTests : PostgresIntegrationTestBase
{
    [Fact]
    public async Task SeedAsync_OnEmptyDatabase_InsertsCategoriesAndProducts()
    {
        await using var context = CreateContext();
        var seeder = new CatalogSeeder(context);

        await seeder.SeedAsync(CancellationToken.None);

        (await context.Categories.CountAsync()).ShouldBeGreaterThan(0);
        (await context.Products.CountAsync()).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task SeedAsync_CalledTwice_DoesNotDuplicateRows()
    {
        await using (var firstContext = CreateContext())
        {
            await new CatalogSeeder(firstContext).SeedAsync(CancellationToken.None);
        }

        await using (var secondContext = CreateContext())
        {
            await new CatalogSeeder(secondContext).SeedAsync(CancellationToken.None);
        }

        await using var verifyContext = CreateContext();
        (await verifyContext.Categories.CountAsync()).ShouldBe(3);
        (await verifyContext.Products.CountAsync()).ShouldBe(6);
    }
}
