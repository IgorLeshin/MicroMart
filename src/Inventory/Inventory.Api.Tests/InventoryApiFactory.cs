using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;

namespace Inventory.Api.Tests;

public sealed class InventoryApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.UseSetting("ConnectionStrings:Inventory", _postgres.GetConnectionString());
        // Program.cs fails fast if these are missing (same style as
        // ConnectionStrings:Inventory); the actual values only need to match
        // what TestJwt signs against below - no real Keycloak involved.
        builder.UseSetting("Authentication:Keycloak:Authority", TestJwt.Issuer);
        builder.UseSetting("Authentication:Keycloak:PublicIssuer", TestJwt.Issuer);
        // Program.cs fails fast if missing (same reasoning as above); no real
        // broker involved in these Api-level tests, same placeholder value as
        // Order.Api.Tests.OrderApiFactory's own Kafka:BootstrapServers.
        builder.UseSetting("Kafka:BootstrapServers", "localhost:0");

        builder.ConfigureServices(services =>
        {
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.TokenValidationParameters.IssuerSigningKey = TestJwt.SigningKey;
                options.TokenValidationParameters.ValidIssuers = [TestJwt.Issuer];
            });
        });
    }

    async Task IAsyncLifetime.InitializeAsync()
    {
        await _postgres.StartAsync();

        // Forces the host to build now: Program.cs's Development-only migrate
        // block runs here, not lazily on the first test's request.
        using var scope = Services.CreateScope();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await base.DisposeAsync();
    }
}
