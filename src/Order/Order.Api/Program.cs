using Microsoft.EntityFrameworkCore;
using Order.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Order")
    ?? throw new InvalidOperationException("ConnectionStrings:Order is not configured.");

// One-off job (NFR-OPS-04), same pattern as Catalog.Api/Basket.Api -
// migrations are a separate, deliberate step, not a side effect of starting.
// Checked before requiring Kafka config below: a migration touches only the
// database, so the migrator container never needs a broker configured.
if (args.Contains("--migrate"))
{
    var migrationOptions = new DbContextOptionsBuilder<OrderDbContext>()
        .UseNpgsql(connectionString)
        .UseSnakeCaseNamingConvention()
        .Options;
    await using var migrationContext = new OrderDbContext(migrationOptions);
    await migrationContext.Database.MigrateAsync();
    return;
}

var kafkaBootstrapServers = builder.Configuration["Kafka:BootstrapServers"]
    ?? throw new InvalidOperationException("Kafka:BootstrapServers is not configured.");

builder.Services.AddOrderInfrastructure(connectionString, kafkaBootstrapServers);
builder.Services.AddSingleton(TimeProvider.System);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    // Local dev-loop convenience only (e.g. `dotnet run` without Compose):
    // migrations still run as a separate job everywhere else.
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
    await db.Database.MigrateAsync();
}

app.MapGet("/health/live", () => Results.Ok());
app.MapGet("/health/ready", async (OrderDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok() : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

app.Run();

public partial class Program;
