using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Inventory.Infrastructure;

// Used only by the `dotnet ef` CLI to generate migrations at design time; the
// running service builds InventoryDbContext through DI instead (Inventory.Api).
public sealed class InventoryDbContextFactory : IDesignTimeDbContextFactory<InventoryDbContext>
{
    public InventoryDbContext CreateDbContext(string[] args)
    {
        // `dotnet ef` only needs to know the provider to read the model - it never
        // opens this connection - so fail fast instead of embedding a working
        // dev credential in source (same reasoning as Order/Basket/CatalogDbContextFactory).
        var connectionString = Environment.GetEnvironmentVariable("INVENTORY_DB_CONNECTION")
            ?? throw new InvalidOperationException(
                "Set INVENTORY_DB_CONNECTION before running `dotnet ef` " +
                "(e.g. Host=localhost;Port=5432;Database=inventory;Username=inventory;Password=<local-dev-value>).");

        var optionsBuilder = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention();

        return new InventoryDbContext(optionsBuilder.Options);
    }
}
