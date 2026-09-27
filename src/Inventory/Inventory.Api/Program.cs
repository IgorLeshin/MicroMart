var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

// No database yet (that's the next step) - nothing to check for readiness,
// same reasoning as Order.Api at the equivalent skeleton stage (PR-0042).
app.MapGet("/health/live", () => Results.Ok());

app.Run();

public partial class Program;
