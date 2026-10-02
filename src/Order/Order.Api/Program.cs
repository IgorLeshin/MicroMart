using System.Security.Claims;
using Order.Api;
using Order.Application;
using Order.Infrastructure;
using BuildingBlocks.Messaging;
using BuildingBlocks.Observability;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Npgsql;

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

builder.AddMicroMartObservability("order-api", tracing => tracing.AddNpgsql().AddSource(MessagingTelemetry.ActivitySourceName));

var kafkaBootstrapServers = builder.Configuration["Kafka:BootstrapServers"]
    ?? throw new InvalidOperationException("Kafka:BootstrapServers is not configured.");
var keycloakAuthority = builder.Configuration["Authentication:Keycloak:Authority"]
    ?? throw new InvalidOperationException("Authentication:Keycloak:Authority is not configured.");
var keycloakPublicIssuer = builder.Configuration["Authentication:Keycloak:PublicIssuer"]
    ?? throw new InvalidOperationException("Authentication:Keycloak:PublicIssuer is not configured.");
var basketBaseUrl = builder.Configuration["Services:Basket:BaseUrl"]
    ?? throw new InvalidOperationException("Services:Basket:BaseUrl is not configured.");

// ADR-0014: Order's own Client Credentials identity for Catalog - reading
// prices/names isn't user-specific, even during one user's checkout
// (ADR-0013). TokenEndpoint is Keycloak's standard path, not a separate
// config key - one less thing to keep in sync with Authority.
var catalogClientOptions = new CatalogClientOptions(
    BaseUrl: builder.Configuration["Services:Catalog:BaseUrl"]
        ?? throw new InvalidOperationException("Services:Catalog:BaseUrl is not configured."),
    TokenEndpoint: $"{keycloakAuthority}/protocol/openid-connect/token",
    ClientId: builder.Configuration["Services:Catalog:ClientId"]
        ?? throw new InvalidOperationException("Services:Catalog:ClientId is not configured."),
    ClientSecret: builder.Configuration["Services:Catalog:ClientSecret"]
        ?? throw new InvalidOperationException("Services:Catalog:ClientSecret is not configured."));

// FR-ORD-07 (docs/07): optional, defaults 5 min / 15 s. TimeSpan format,
// e.g. Order__Saga__Timeout=00:05:00.
var sagaSettings = new SagaSettings(
    builder.Configuration.GetValue("Order:Saga:Timeout", SagaSettings.Default.Timeout),
    builder.Configuration.GetValue("Order:Saga:SweepInterval", SagaSettings.Default.SweepInterval));

builder.Services.AddOrderInfrastructure(connectionString, kafkaBootstrapServers, basketBaseUrl, catalogClientOptions, sagaSettings);
// docs/04 Polly section: AddOrderInfrastructure's AddMicroMartResilienceHandler
// calls already registered "basket-circuit-breaker"/"catalog-circuit-breaker"
// checks (tag "ready") - this adds the DB check alongside them.
builder.Services.AddHealthChecks().AddDbContextCheck<OrderDbContext>(tags: ["ready"]);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<CreateOrderHandler>();
builder.Services.AddScoped<ListOrdersHandler>();
builder.Services.AddScoped<GetOrderByIdHandler>();
builder.Services.AddScoped<CancelOrderHandler>();
builder.Services.AddScoped<CompleteOrderHandler>();
builder.Services.AddScoped<GetOrderSagaHandler>();
builder.Services.AddScoped<IValidator<ListOrdersQuery>, ListOrdersQueryValidator>();

// ADR-0014: defense in depth - Order validates the token itself rather than
// trusting that Gateway already checked it, same reasoning as Catalog/Basket.
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Same reasoning as Basket.Api: CallerId.From needs the raw "sub" claim.
        options.MapInboundClaims = false;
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
    var db = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
    await db.Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health/live", () => Results.Ok());
// Default ResultStatusCodes: Healthy/Degraded -> 200, Unhealthy -> 503 - a
// service stays in rotation with an open circuit breaker (Degraded) but
// drops out if its own database is unreachable (Unhealthy), matching docs/04.
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.MapOrderEndpoints();
app.MapOrderTransitionEndpoints();

app.Run();

public partial class Program;
