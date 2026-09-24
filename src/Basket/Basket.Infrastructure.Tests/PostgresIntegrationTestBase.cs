using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace Basket.Infrastructure.Tests;

public abstract class PostgresIntegrationTestBase : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    protected BasketDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<BasketDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .UseSnakeCaseNamingConvention()
            .Options;

        return new BasketDbContext(options);
    }
}
