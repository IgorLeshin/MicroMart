using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Gateway.Tests;

// Program.cs fails fast if any Authentication:Keycloak:* value is missing
// (same fail-fast style as Catalog.Api's connection string), so every test
// needs at least well-formed placeholder values - none of these tests talk
// to a real Keycloak. A static OpenIdConnectConfiguration replaces discovery
// (options.Authority would otherwise make the handler fetch
// http://keycloak-internal.test/.well-known/openid-configuration for real,
// which does not exist), so tests exercising /bff/login and /bff/logout stay
// fast and network-free while still exercising the real redirect-rewrite
// logic in Program.cs.
public sealed class GatewayTestFactory : WebApplicationFactory<Program>
{
    private const string InternalBaseUrl = "http://keycloak-internal.test";
    public const string PublicBaseUrl = "http://localhost.invalid:8081";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // UseSetting, not ConfigureAppConfiguration: Program.cs reads these
        // via builder.Configuration[...] synchronously before builder.Build()
        // runs, so a configuration source merged in later (as
        // ConfigureAppConfiguration's callback would be) is invisible to that
        // read - same reasoning as CatalogApiFactory's ConnectionStrings:Catalog.
        builder.UseSetting("Authentication:Keycloak:Authority", $"{InternalBaseUrl}/realms/micromart");
        builder.UseSetting("Authentication:Keycloak:InternalBaseUrl", InternalBaseUrl);
        builder.UseSetting("Authentication:Keycloak:PublicBaseUrl", PublicBaseUrl);
        builder.UseSetting("Authentication:Keycloak:ClientId", "gateway-bff");
        builder.UseSetting("Authentication:Keycloak:ClientSecret", "test-secret");

        builder.ConfigureServices(services =>
        {
            services.PostConfigure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, options =>
            {
                // AddOpenIdConnect's own PostConfigure already ran by the time
                // this one does (it's registered first) and, seeing no
                // options.Configuration, already built a live discovery-based
                // ConfigurationManager pointed at a host that does not exist.
                // The handler reads options.ConfigurationManager at request
                // time, not options.Configuration, so only overwriting that
                // field - not Configuration - actually replaces it.
                var configuration = new OpenIdConnectConfiguration
                {
                    Issuer = $"{InternalBaseUrl}/realms/micromart",
                    AuthorizationEndpoint = $"{InternalBaseUrl}/realms/micromart/protocol/openid-connect/auth",
                    TokenEndpoint = $"{InternalBaseUrl}/realms/micromart/protocol/openid-connect/token",
                    EndSessionEndpoint = $"{InternalBaseUrl}/realms/micromart/protocol/openid-connect/logout",
                    JwksUri = $"{InternalBaseUrl}/realms/micromart/protocol/openid-connect/certs",
                };
                options.Configuration = configuration;
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
            });
        });
    }
}
