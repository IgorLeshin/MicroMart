using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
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
    // Internal (not private): TokenRefreshTests reuses it to build a
    // FakeTokenEndpoint-pointed OpenIdConnectConfiguration that still shares
    // the same Issuer as this factory's default, network-free one.
    internal const string InternalBaseUrl = "http://keycloak-internal.test";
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
        // Program.cs fails fast on this too (Gateway:TrustedProxy) - no test
        // here goes through UseForwardedHeaders behind a real proxy, so any
        // well-formed single IP satisfies it.
        builder.UseSetting("Gateway:TrustedProxy", "127.0.0.1");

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

            // Test-only endpoint, injected via IStartupFilter rather than
            // added to Program.cs: establishes a real cookie-authenticated
            // session (via the actual cookie handler/ticket store, not a
            // hand-rolled fake) carrying a fake access_token, so tests can
            // exercise "authenticated caller -> Gateway forwards the real
            // token downstream" without a live Keycloak round-trip.
            services.AddSingleton<IStartupFilter>(new TestSignInStartupFilter());
        });
    }

    public const string TestAccessToken = "test-access-token";
    public const string TestUsername = "customer1";

    private sealed class TestSignInStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Map("/test-only/sign-in", signInApp => signInApp.Run(async context =>
            {
                var identity = new ClaimsIdentity(
                    [new Claim(ClaimTypes.Name, TestUsername), new Claim("preferred_username", TestUsername)],
                    CookieAuthenticationDefaults.AuthenticationScheme);
                var properties = new AuthenticationProperties();
                // expiresAt/refreshToken: optional, only set by
                // TokenRefreshTests - every other test omits them, so
                // TokenRefreshNeeded.Check (no expires_at token present)
                // stays false and OnValidatePrincipal is a no-op for them,
                // same as before this endpoint grew these query params.
                var tokens = new List<AuthenticationToken> { new() { Name = "access_token", Value = TestAccessToken } };
                if (context.Request.Query.TryGetValue("expiresAt", out var expiresAt))
                {
                    tokens.Add(new AuthenticationToken { Name = "expires_at", Value = expiresAt.ToString() });
                }
                if (context.Request.Query.TryGetValue("refreshToken", out var refreshToken))
                {
                    tokens.Add(new AuthenticationToken { Name = "refresh_token", Value = refreshToken.ToString() });
                }
                properties.StoreTokens(tokens);
                await context.SignInAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), properties);
            }));
            next(app);
        };
    }
}
