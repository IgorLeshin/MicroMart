using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;

namespace Catalog.Api.Tests;

public sealed class CatalogApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.UseSetting("ConnectionStrings:Catalog", _postgres.GetConnectionString());
        // Program.cs fails fast if these are missing (same style as
        // ConnectionStrings:Catalog); the actual values only need to match
        // what TestJwt signs against below - no real Keycloak involved.
        builder.UseSetting("Authentication:Keycloak:Authority", TestJwt.Issuer);
        builder.UseSetting("Authentication:Keycloak:PublicIssuer", TestJwt.Issuer);

        builder.ConfigureServices(services =>
        {
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                // Replaces JWKS discovery (options.Authority would otherwise
                // fetch http://test-issuer.invalid/.well-known/... for real)
                // with a symmetric key TestJwt signs test tokens with - this
                // exercises Catalog's own authorization wiring (roles,
                // policy), not Keycloak's real RS256 signing, which is
                // already proven by the live Gateway<->Keycloak verification
                // elsewhere in this phase.
                options.TokenValidationParameters.IssuerSigningKey = TestJwt.SigningKey;
                // Overwrites (not adds to) whatever ValidIssuers Program.cs's
                // own AddJwtBearer delegate already set, for a clean single
                // source of truth in tests.
                options.TokenValidationParameters.ValidIssuers = [TestJwt.Issuer];
            });
        });
    }

    async Task IAsyncLifetime.InitializeAsync()
    {
        await _postgres.StartAsync();

        // Forces the host to build now: Program.cs's Development-only block
        // (migrate + seed) runs here, not lazily on the first test's request.
        // This factory has no migration logic of its own - if that block in
        // Program.cs is ever moved/removed (e.g. once Compose gets its own
        // migrator job), this factory needs updating too, or every test here
        // fails with "relation does not exist".
        using var scope = Services.CreateScope();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await base.DisposeAsync();
    }
}
