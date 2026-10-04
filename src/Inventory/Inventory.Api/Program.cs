using System.Security.Claims;
using BuildingBlocks.Messaging;
using BuildingBlocks.Observability;
using Inventory.Api;
using Inventory.Api.Reservations;
using Inventory.Api.Stock;
using Inventory.Application;
using Inventory.Infrastructure;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Inventory")
    ?? throw new InvalidOperationException("ConnectionStrings:Inventory is not configured.");

// One-off job (NFR-OPS-04), same pattern as Order.Api/Catalog.Api - checked
// before requiring Keycloak config below, same fix as PR-0044/PR-0046's bug
// (a migrator container never needs auth configured).
if (args.Contains("--migrate"))
{
    var migrationOptions = new DbContextOptionsBuilder<InventoryDbContext>()
        .UseNpgsql(connectionString)
        .UseSnakeCaseNamingConvention()
        .Options;
    await using var migrationContext = new InventoryDbContext(migrationOptions);
    await migrationContext.Database.MigrateAsync();
    return;
}

builder.AddMicroMartObservability(
    "inventory-api",
    tracing => tracing.AddNpgsql().AddSource(MessagingTelemetry.ActivitySourceName),
    meterNames: [MessagingTelemetry.MeterName]);

var keycloakAuthority = builder.Configuration["Authentication:Keycloak:Authority"]
    ?? throw new InvalidOperationException("Authentication:Keycloak:Authority is not configured.");
var keycloakPublicIssuer = builder.Configuration["Authentication:Keycloak:PublicIssuer"]
    ?? throw new InvalidOperationException("Authentication:Keycloak:PublicIssuer is not configured.");
var kafkaBootstrapServers = builder.Configuration["Kafka:BootstrapServers"]
    ?? throw new InvalidOperationException("Kafka:BootstrapServers is not configured.");

builder.Services.AddInventoryInfrastructure(connectionString, kafkaBootstrapServers);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<GetStockHandler>();
builder.Services.AddScoped<ListStockHandler>();
builder.Services.AddScoped<SetStockHandler>();
builder.Services.AddScoped<GetReservationHandler>();
builder.Services.AddScoped<IValidator<SetStockCommand>, SetStockCommandValidator>();

// ADR-0014: defense in depth - Inventory validates the token itself rather
// than trusting that Gateway already checked it, same reasoning as
// Catalog/Basket/Order.
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = keycloakAuthority;
        // Dev-only (NFR-SEC-05): no TLS anywhere in this stack yet.
        options.RequireHttpsMetadata = false;
        options.TokenValidationParameters.ValidateAudience = false;
        options.TokenValidationParameters.ValidIssuers = [keycloakAuthority, keycloakPublicIssuer];
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                RealmRoleClaimsMapper.AddRealmRoles((ClaimsIdentity)context.Principal!.Identity!);
                return Task.CompletedTask;
            },
        };
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AdminAuthorization.PolicyName, policy => policy.RequireRole(AdminAuthorization.RoleName));

builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Extensions.TryAdd("traceId", context.HttpContext.TraceIdentifier);
        context.ProblemDetails.Extensions.TryAdd("code", "error");
    };
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    // Local dev-loop convenience only (e.g. `dotnet run` without Compose):
    // migrations still run as a separate job everywhere else.
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
    await db.Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health/live", () => Results.Ok());
app.MapGet("/health/ready", async (InventoryDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok() : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

app.MapStockEndpoints();
app.MapReservationEndpoints();

app.Run();

public partial class Program;
