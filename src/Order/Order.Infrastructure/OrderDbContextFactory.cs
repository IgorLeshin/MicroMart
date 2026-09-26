using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Order.Infrastructure;

// Used only by the `dotnet ef` CLI to generate migrations at design time; the
// running service builds OrderDbContext through DI instead (Order.Api).
public sealed class OrderDbContextFactory : IDesignTimeDbContextFactory<OrderDbContext>
{
    public OrderDbContext CreateDbContext(string[] args)
    {
        // `dotnet ef` only needs to know the provider to read the model - it never
        // opens this connection - so fail fast instead of embedding a working
        // dev credential in source (same reasoning as Basket/CatalogDbContextFactory).
        var connectionString = Environment.GetEnvironmentVariable("ORDER_DB_CONNECTION")
            ?? throw new InvalidOperationException(
                "Set ORDER_DB_CONNECTION before running `dotnet ef` " +
                "(e.g. Host=localhost;Port=5432;Database=order;Username=order;Password=<local-dev-value>).");

        var optionsBuilder = new DbContextOptionsBuilder<OrderDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention();

        return new OrderDbContext(optionsBuilder.Options);
    }
}
