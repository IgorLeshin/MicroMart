using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;

namespace Payment.Api.Tests;

// Two hosts, as in the two kinds of environment: runtime override on (local
// compose / overlays/local) and off (everything else, the default).
public abstract class PaymentApiFactory(bool allowRuntimeOverride) : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.UseSetting("ConnectionStrings:Payment", _postgres.GetConnectionString());
        // Program.cs fails fast if these are missing; the values only need to
        // match what TestJwt signs against - no real Keycloak or broker.
        builder.UseSetting("Authentication:Keycloak:Authority", TestJwt.Issuer);
        builder.UseSetting("Authentication:Keycloak:PublicIssuer", TestJwt.Issuer);
        builder.UseSetting("Kafka:BootstrapServers", "localhost:0");
        builder.UseSetting("Payment:FakeProvider:Mode", "Decline");
        builder.UseSetting("Payment:FakeProvider:AllowRuntimeOverride", allowRuntimeOverride ? "true" : "false");

        builder.ConfigureServices(services =>
        {
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.TokenValidationParameters.IssuerSigningKey = TestJwt.SigningKey;
                options.TokenValidationParameters.ValidIssuers = [TestJwt.Issuer];
            });
        });
    }

    public HttpClient CreateClientAs(string username, params string[] roles)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken(username, roles));
        return client;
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

public sealed class LocalPaymentApiFactory() : PaymentApiFactory(allowRuntimeOverride: true);

public sealed class DefaultPaymentApiFactory() : PaymentApiFactory(allowRuntimeOverride: false);
