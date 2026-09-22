using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Catalog.Infrastructure;

// Used only by the `dotnet ef` CLI to generate migrations at design time; the
// running service builds CatalogDbContext through DI instead (Catalog.Api).
public sealed class CatalogDbContextFactory : IDesignTimeDbContextFactory<CatalogDbContext>
{
    public CatalogDbContext CreateDbContext(string[] args)
    {
        // `dotnet ef` only needs to know the provider to read the model - it never
        // opens this connection - so fail fast instead of embedding a working
        // dev credential in source (avoids it being copy-pasted into real config
        // later, and avoids tripping secret scanners on a checked-in password).
        var connectionString = Environment.GetEnvironmentVariable("CATALOG_DB_CONNECTION")
            ?? throw new InvalidOperationException(
                "Set CATALOG_DB_CONNECTION before running `dotnet ef` " +
                "(e.g. Host=localhost;Port=5432;Database=catalog;Username=catalog;Password=<local-dev-value>).");

        var optionsBuilder = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention();

        return new CatalogDbContext(optionsBuilder.Options);
    }
}
