var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

// /health/ready is not wired up yet - it needs a real dependency to check
// (the database, added with the outbox in the next phase-3 step) rather than
// always answering 200, which would just be a NFR-OPS-02 checkbox, not a
// real readiness signal.
app.MapGet("/health/live", () => Results.Ok());

app.Run();

public partial class Program;
