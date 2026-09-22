using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Catalog.Infrastructure;

// Used only by the `dotnet ef` CLI to generate migrations at design time; the
// running service builds CatalogDbContext through DI instead (Catalog.Api).
public sealed class CatalogDbContextFactory : IDesignTimeDbContextFactory<CatalogDbContext>
{
    public CatalogDbContext CreateDbContext(string[] args)
    {
        // dev-only fallback: matches the local Postgres container in docker-compose,
        // never connected to for `migrations add` (only the model is read).
        var connectionString = Environment.GetEnvironmentVariable("CATALOG_DB_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=catalog;Username=catalog;Password=catalog-dev-only";

        var optionsBuilder = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention();

        return new CatalogDbContext(optionsBuilder.Options);
    }
}
