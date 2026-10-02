using System.Security.Claims;
using BuildingBlocks.Messaging;
using BuildingBlocks.Observability;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Payment.Api;
using Payment.Api.FakeProvider;
using Payment.Api.Payments;
using Payment.Application;
using Payment.Infrastructure;
using Payment.Infrastructure.Provider;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Payment")
    ?? throw new InvalidOperationException("ConnectionStrings:Payment is not configured.");

// One-off job (NFR-OPS-04), same pattern as Inventory.Api - checked before
// requiring Keycloak/Kafka config below: a migrator never needs them.
if (args.Contains("--migrate"))
{
    var migrationOptions = new DbContextOptionsBuilder<PaymentDbContext>()
        .UseNpgsql(connectionString)
        .UseSnakeCaseNamingConvention()
        .Options;
    await using var migrationContext = new PaymentDbContext(migrationOptions);
    await migrationContext.Database.MigrateAsync();
    return;
}

// "Polly": the resilience pipeline's own metrics (attempts, retries,
// timeouts) - how often the fake provider made Payment retry.
builder.AddMicroMartObservability(
    "payment-api",
    tracing => tracing.AddNpgsql().AddSource(MessagingTelemetry.ActivitySourceName),
    meterNames: [MessagingTelemetry.MeterName, "Polly"]);

var keycloakAuthority = builder.Configuration["Authentication:Keycloak:Authority"]
    ?? throw new InvalidOperationException("Authentication:Keycloak:Authority is not configured.");
var keycloakPublicIssuer = builder.Configuration["Authentication:Keycloak:PublicIssuer"]
    ?? throw new InvalidOperationException("Authentication:Keycloak:PublicIssuer is not configured.");
var kafkaBootstrapServers = builder.Configuration["Kafka:BootstrapServers"]
    ?? throw new InvalidOperationException("Kafka:BootstrapServers is not configured.");

// FR-PAY-01: the default behavior from the environment
// (Payment__FakeProvider__Mode / __FailureRate), Succeed when unset. A typo
// fails the start instead of silently behaving differently from what E2E expects.
var fakeProvider = builder.Configuration.GetSection("Payment:FakeProvider");
var configuredMode = fakeProvider["Mode"] ?? nameof(FakeProviderMode.Succeed);
var configuredRate = fakeProvider.GetValue("FailureRate", FakeProviderSettings.DefaultFailureRate);
if (!FakeProviderSettings.TryCreate(configuredMode, configuredRate, out var initialProviderSettings))
{
    throw new InvalidOperationException(
        $"Payment:FakeProvider:Mode must be one of {string.Join(", ", Enum.GetNames<FakeProviderMode>())} " +
        "and Payment:FakeProvider:FailureRate between 0 and 1.");
}

var allowRuntimeOverride = fakeProvider.GetValue<bool>("AllowRuntimeOverride");

builder.Services.AddPaymentInfrastructure(
    connectionString, kafkaBootstrapServers, initialProviderSettings, PaymentProviderResilienceOptions.Default);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<GetPaymentHandler>();

// ADR-0014: defense in depth - Payment validates the token itself rather
// than trusting that Gateway already checked it, same as the other services.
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
    var db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
    await db.Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health/live", () => Results.Ok());
app.MapGet("/health/ready", async (PaymentDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok() : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

app.MapPaymentEndpoints();
if (allowRuntimeOverride)
{
    // Only configuration guards this switch (security review, step 6): if
    // it is ever on outside a local environment, the startup log says so.
    StartupLog.FakeProviderOverrideEnabled(app.Logger);
    app.MapFakeProviderEndpoints();
}

app.Run();

public partial class Program;
