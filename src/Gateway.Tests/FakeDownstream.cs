using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gateway.Tests;

// A minimal real HTTP server standing in for Catalog (or any downstream
// service) in tests that need to see what Gateway's YARP transform actually
// puts on the wire - GatewayTestFactory's own config points the "catalog"
// cluster at an empty address, which is enough for CSRF/auth-shape tests
// that only care whether a request got past Gateway's own checks, but not
// for verifying header content, which needs something to actually receive
// the proxied request.
public sealed class FakeDownstream : IAsyncDisposable
{
    private readonly WebApplication _app;

    public string Address { get; }
    public string? LastAuthorizationHeader { get; private set; }

    // Kestrel's per-TCP-connection id for every request received, in order -
    // lets tests see whether Gateway reused a pooled upstream connection.
    public IReadOnlyCollection<string> ConnectionIds => [.. _connectionIds];

    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _connectionIds = new();

    private FakeDownstream(WebApplication app, string address)
    {
        _app = app;
        Address = address;
    }

    public static async Task<FakeDownstream> StartAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();

        FakeDownstream? self = null;
        app.MapMethods("/{**catchAll}", ["GET", "POST", "PUT", "PATCH", "DELETE"], (HttpContext context) =>
        {
            self!.LastAuthorizationHeader = context.Request.Headers.Authorization.FirstOrDefault();
            self._connectionIds.Enqueue(context.Connection.Id);
            return Results.Ok();
        });

        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First();

        self = new FakeDownstream(app, address);
        return self;
    }

    public async ValueTask DisposeAsync() => await _app.StopAsync();
}
