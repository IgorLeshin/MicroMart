var builder = WebApplication.CreateBuilder(args);

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

// No business logic here (ADR-0004): routing only. Catalog is never exposed
// directly to clients (NFR-ARC-02) - everything under /api/v1 goes through
// this proxy to the service configured in the ReverseProxy:Clusters section.
app.MapGet("/health/live", () => Results.Ok());
app.MapGet("/health/ready", () => Results.Ok());

app.MapReverseProxy();

app.Run();

public partial class Program;
