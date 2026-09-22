using Catalog.Domain;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace Catalog.Infrastructure.Tests;

public sealed class CatalogDbContextTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    public async Task SavingAndReadingProduct_RoundTripsThroughSnakeCaseColumns()
    {
        var category = Category.Create("Mugs");
        var product = Product.Create("Mug", "A mug.", Money.Create(9.99m, "EUR"), "https://example.test/mug.png", category.Id);

        await using var writeContext = CreateContext();
        writeContext.Categories.Add(category);
        writeContext.Products.Add(product);
        await writeContext.SaveChangesAsync();

        await using var readContext = CreateContext();
        var loaded = await readContext.Products.SingleAsync(p => p.Id == product.Id);

        loaded.Name.ShouldBe("Mug");
        loaded.Description.ShouldBe("A mug.");
        loaded.ImageUrl.ShouldBe("https://example.test/mug.png");
        loaded.Price.Amount.ShouldBe(9.99m);
        loaded.Price.Currency.ShouldBe("EUR");
        loaded.CategoryId.ShouldBe(category.Id);
    }

    [Fact]
    public async Task DeletingCategoryWithProducts_IsRejected()
    {
        var category = Category.Create("Mugs");
        var product = Product.Create("Mug", "A mug.", Money.Create(9.99m, "EUR"), "https://example.test/mug.png", category.Id);

        await using var context = CreateContext();
        context.Categories.Add(category);
        context.Products.Add(product);
        await context.SaveChangesAsync();

        // OnDelete(Restrict) (ProductConfiguration) means EF's change tracker rejects
        // this the moment the relationship is severed, before any SQL is sent - the
        // FK's ON DELETE RESTRICT at the database level is a second, redundant guard.
        Should.Throw<InvalidOperationException>(() => context.Categories.Remove(category));
    }

    private CatalogDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .UseSnakeCaseNamingConvention()
            .Options;

        return new CatalogDbContext(options);
    }
}
