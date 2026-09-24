using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Basket.Infrastructure;

// Used only by the `dotnet ef` CLI to generate migrations at design time; the
// running service builds BasketDbContext through DI instead (Basket.Api).
public sealed class BasketDbContextFactory : IDesignTimeDbContextFactory<BasketDbContext>
{
    public BasketDbContext CreateDbContext(string[] args)
    {
        // `dotnet ef` only needs to know the provider to read the model - it never
        // opens this connection - so fail fast instead of embedding a working
        // dev credential in source (avoids it being copy-pasted into real config
        // later, and avoids tripping secret scanners on a checked-in password).
        var connectionString = Environment.GetEnvironmentVariable("BASKET_DB_CONNECTION")
            ?? throw new InvalidOperationException(
                "Set BASKET_DB_CONNECTION before running `dotnet ef` " +
                "(e.g. Host=localhost;Port=5432;Database=basket;Username=basket;Password=<local-dev-value>).");

        var optionsBuilder = new DbContextOptionsBuilder<BasketDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention();

        return new BasketDbContext(optionsBuilder.Options);
    }
}
