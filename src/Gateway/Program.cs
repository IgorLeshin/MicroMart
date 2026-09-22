var builder = WebApplication.CreateBuilder(args);

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

// No business logic here (ADR-0004): routing only. Everything under /api/v1
// goes through this proxy to the service configured in the
// ReverseProxy:Clusters section - the routing groundwork NFR-ARC-02 needs,
// though that requirement isn't fully met until Compose/K8s also stop
// publishing Catalog's own port directly to clients.
app.MapGet("/health/live", () => Results.Ok());
app.MapGet("/health/ready", () => Results.Ok());

app.MapReverseProxy();

app.Run();

public partial class Program;
