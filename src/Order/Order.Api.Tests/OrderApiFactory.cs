using Order.Application;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;

namespace Order.Api.Tests;

public sealed class OrderApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

    // Exposed so tests can seed baskets/products before calling createOrder.
    public FakeBasketClient BasketClient { get; } = new();

    public FakeCatalogClient CatalogClient { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.UseSetting("ConnectionStrings:Order", _postgres.GetConnectionString());
        // Program.cs fails fast if these are missing (same style as
        // ConnectionStrings:Order); the actual values only need to match
        // what TestJwt signs against below - no real Keycloak involved.
        builder.UseSetting("Authentication:Keycloak:Authority", TestJwt.Issuer);
        builder.UseSetting("Authentication:Keycloak:PublicIssuer", TestJwt.Issuer);
        // Never actually dialed - the outbox relay's producer connects
        // lazily (librdkafka), and no test here waits on a real delivery;
        // that is Order.Infrastructure.Tests/OutboxRelayServiceTests' job.
        builder.UseSetting("Kafka:BootstrapServers", "localhost:0");
        // Never actually dialed either - IBasketClient/ICatalogClient are
        // replaced with fakes below before anything tries to use them.
        builder.UseSetting("Services:Basket:BaseUrl", "http://localhost");
        builder.UseSetting("Services:Catalog:BaseUrl", "http://localhost");
        builder.UseSetting("Services:Catalog:ClientId", "unused-in-tests");
        builder.UseSetting("Services:Catalog:ClientSecret", "unused-in-tests");

        builder.ConfigureServices(services =>
        {
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                // Replaces JWKS discovery with a symmetric key TestJwt signs
                // test tokens with - exercises Order's own JWT wiring, not
                // Keycloak's real RS256 signing.
                options.TokenValidationParameters.IssuerSigningKey = TestJwt.SigningKey;
                options.TokenValidationParameters.ValidIssuers = [TestJwt.Issuer];
            });

            services.RemoveAll<IBasketClient>();
            services.AddSingleton<IBasketClient>(BasketClient);
            services.RemoveAll<ICatalogClient>();
            services.AddSingleton<ICatalogClient>(CatalogClient);
        });
    }

    async Task IAsyncLifetime.InitializeAsync()
    {
        await _postgres.StartAsync();

        // Forces the host to build now: Program.cs's Development-only
        // migrate block runs here, not lazily on the first test's request.
        using var scope = Services.CreateScope();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await base.DisposeAsync();
    }
}
