using Basket.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;

namespace Basket.Api.Tests;

public sealed class BasketApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

    // Exposed so tests can seed product summaries before calling an endpoint
    // that enriches a basket (FR-BSK-03/05) - see FakeCatalogClient.
    public FakeCatalogClient CatalogClient { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.UseSetting("ConnectionStrings:Basket", _postgres.GetConnectionString());
        // Program.cs fails fast if these are missing (same style as
        // ConnectionStrings:Basket); the actual values only need to match
        // what TestJwt signs against below - no real Keycloak involved.
        builder.UseSetting("Authentication:Keycloak:Authority", TestJwt.Issuer);
        builder.UseSetting("Authentication:Keycloak:PublicIssuer", TestJwt.Issuer);
        // Never actually connected to - AddBasketInfrastructure only reads
        // this value to configure AddStackExchangeRedisCache, and the
        // IDistributedCache registration it produces gets replaced below
        // before anything tries to use it.
        builder.UseSetting("ConnectionStrings:BasketRedis", "localhost:0");
        // Program.cs fails fast if these are missing too; never actually
        // dialed - ICatalogClient is replaced with FakeCatalogClient below
        // before anything tries to use the real HttpCatalogClient/token flow.
        builder.UseSetting("Services:Catalog:BaseUrl", "http://localhost");
        builder.UseSetting("Services:Catalog:ClientId", "unused-in-tests");
        builder.UseSetting("Services:Catalog:ClientSecret", "unused-in-tests");

        builder.ConfigureServices(services =>
        {
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                // Replaces JWKS discovery with a symmetric key TestJwt signs
                // test tokens with - exercises Basket's own JWT wiring
                // (issuer/signature check, sub -> CallerId), not Keycloak's
                // real RS256 signing.
                options.TokenValidationParameters.IssuerSigningKey = TestJwt.SigningKey;
                options.TokenValidationParameters.ValidIssuers = [TestJwt.Issuer];
            });

            // Swaps the real Redis client for an in-memory IDistributedCache -
            // these Api tests are about endpoint/auth wiring, not Redis
            // fidelity (CachedBasketRepositoryTests, against a real Redis
            // container, owns that). RemoveAll first: AddStackExchangeRedisCache
            // already registered IDistributedCache via TryAddSingleton, which
            // AddDistributedMemoryCache's own TryAddSingleton would silently
            // no-op against otherwise.
            services.RemoveAll<IDistributedCache>();
            services.AddDistributedMemoryCache();

            // Same reasoning: no real Catalog or Keycloak service-account
            // flow in these tests, just the fake enrichment source above.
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
