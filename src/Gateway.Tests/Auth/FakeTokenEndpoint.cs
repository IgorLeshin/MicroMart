using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gateway.Tests.Auth;

// A minimal real HTTP server standing in for Keycloak's token endpoint -
// GatewayTestFactory's default OpenIdConnectConfiguration deliberately
// points TokenEndpoint nowhere (network-free by default for every test that
// doesn't need this), so TokenRefreshTests substitutes this instead, the
// same way FakeDownstream substitutes for Catalog.
public sealed class FakeTokenEndpoint : IAsyncDisposable
{
    private readonly WebApplication _app;

    public string Address { get; }
    public string? LastRequestBody { get; private set; }

    // Mutable, not constructor-only: a test can flip this mid-run to
    // simulate a refresh token dying between two requests through the same
    // authenticated client.
    public Func<HttpContext, Task> RespondWith { get; set; } = Success("fallback-access-token", "fallback-refresh-token", 300);

    private FakeTokenEndpoint(WebApplication app, string address)
    {
        _app = app;
        Address = address;
    }

    public static async Task<FakeTokenEndpoint> StartAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();

        FakeTokenEndpoint? self = null;
        app.MapPost("/token", async (HttpContext context) =>
        {
            using var reader = new StreamReader(context.Request.Body);
            self!.LastRequestBody = await reader.ReadToEndAsync();
            await self.RespondWith(context);
        });

        await app.StartAsync();
        var baseAddress = app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First();

        self = new FakeTokenEndpoint(app, $"{baseAddress}/token");
        return self;
    }

    public static Func<HttpContext, Task> Success(string accessToken, string refreshToken, int expiresIn) => context =>
        context.Response.WriteAsJsonAsync(new { access_token = accessToken, refresh_token = refreshToken, expires_in = expiresIn });

    public static Func<HttpContext, Task> Failure() => context =>
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return context.Response.WriteAsJsonAsync(new { error = "invalid_grant" });
    };

    public async ValueTask DisposeAsync() => await _app.StopAsync();
}
