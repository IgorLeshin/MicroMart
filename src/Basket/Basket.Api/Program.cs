using Basket.Api;
using Basket.Application;
using Basket.Infrastructure;
using BuildingBlocks.Observability;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Basket")
    ?? throw new InvalidOperationException("ConnectionStrings:Basket is not configured.");

// One-off job (NFR-OPS-04), same pattern as Catalog.Api - migrations are a
// separate, deliberate step, not a side effect of starting the app. Checked
// here, before Redis/Keycloak/Catalog config below is required: a migration
// touches only the database, so the migrator container never needs any of
// that configured (a real bug this once was - Services:Catalog:BaseUrl was
// required unconditionally, and basket-migrator in compose has no reason to
// set it).
if (args.Contains("--migrate"))
{
    var migrationOptions = new DbContextOptionsBuilder<BasketDbContext>()
        .UseNpgsql(connectionString)
        .UseSnakeCaseNamingConvention()
        .Options;
    await using var migrationContext = new BasketDbContext(migrationOptions);
    await migrationContext.Database.MigrateAsync();
    return;
}

builder.AddMicroMartObservability("basket-api", tracing => tracing.AddNpgsql());

var redisConnectionString = builder.Configuration.GetConnectionString("BasketRedis")
    ?? throw new InvalidOperationException("ConnectionStrings:BasketRedis is not configured.");
var keycloakAuthority = builder.Configuration["Authentication:Keycloak:Authority"]
    ?? throw new InvalidOperationException("Authentication:Keycloak:Authority is not configured.");
var keycloakPublicIssuer = builder.Configuration["Authentication:Keycloak:PublicIssuer"]
    ?? throw new InvalidOperationException("Authentication:Keycloak:PublicIssuer is not configured.");
// FR-BSK-02: "the period is configurable, 90 days since the last change by default" - configurable via
// Basket__RetentionDays, defaulting to 90 when unset.
var retentionPeriod = TimeSpan.FromDays(builder.Configuration.GetValue("Basket:RetentionDays", 90));

// FR-BSK-03/05, ADR-0014: Basket calls Catalog's batchGetProducts with its
// own Client Credentials identity, not the caller's JWT - reading the
// catalog isn't user-specific. TokenEndpoint is Keycloak's standard path,
// not a separate config key - one less thing to keep in sync with Authority.
var catalogClientOptions = new CatalogClientOptions(
    BaseUrl: builder.Configuration["Services:Catalog:BaseUrl"]
        ?? throw new InvalidOperationException("Services:Catalog:BaseUrl is not configured."),
    TokenEndpoint: $"{keycloakAuthority}/protocol/openid-connect/token",
    ClientId: builder.Configuration["Services:Catalog:ClientId"]
        ?? throw new InvalidOperationException("Services:Catalog:ClientId is not configured."),
    ClientSecret: builder.Configuration["Services:Catalog:ClientSecret"]
        ?? throw new InvalidOperationException("Services:Catalog:ClientSecret is not configured."));

builder.Services.AddBasketInfrastructure(connectionString, redisConnectionString, retentionPeriod, catalogClientOptions);
// docs/04 Polly section: AddBasketInfrastructure's AddMicroMartResilienceHandler
// call already registered the "catalog-circuit-breaker" check (tag "ready") -
// this adds the DB check alongside it, so /health/ready degrades independently
// for each.
builder.Services.AddHealthChecks().AddDbContextCheck<BasketDbContext>(tags: ["ready"]);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<GetBasketHandler>();
builder.Services.AddScoped<ClearBasketHandler>();
builder.Services.AddScoped<AddBasketItemHandler>();
builder.Services.AddScoped<SetBasketItemQuantityHandler>();
builder.Services.AddScoped<RemoveBasketItemHandler>();
builder.Services.AddScoped<IValidator<AddBasketItemCommand>, AddBasketItemCommandValidator>();
builder.Services.AddScoped<IValidator<SetBasketItemQuantityCommand>, SetBasketItemQuantityCommandValidator>();

// ADR-0014: defense in depth - Basket validates the token itself rather than
// trusting that Gateway already checked it, same reasoning as Catalog.Api.
// Unlike Catalog, no role mapping/policy is needed here - every basket
// operation just needs "some authenticated user", enforced by
// RequireAuthorization() in BasketEndpoints with no specific policy.
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // The framework's default inbound claim map silently renames "sub"
        // to the long ClaimTypes.NameIdentifier URI (it doesn't touch
        // "realm_access" or other claims outside its fixed list) - disabled
        // so CallerId.From can read the raw "sub" claim Keycloak actually
        // sends, matching how RealmRoleClaimsMapper reads "realm_access" in
        // Catalog.Api. Caught by BasketEndpointsTests, not by reading code.
        options.MapInboundClaims = false;
        // JWKS discovery happens over the internal Compose network.
        options.Authority = keycloakAuthority;
        // Dev-only (NFR-SEC-05): no TLS anywhere in this stack yet.
        options.RequireHttpsMetadata = false;
        // Same rationale as Catalog.Api / ADR-0014's dated note: this
        // realm's access tokens carry no `aud` claim.
        options.TokenValidationParameters.ValidateAudience = false;
        // Dual-issuer situation Gateway/Catalog also have: `iss` reflects
        // the host the browser used during login (public), not the internal
        // address this service fetches JWKS from.
        options.TokenValidationParameters.ValidIssuers = [keycloakAuthority, keycloakPublicIssuer];
    });
builder.Services.AddAuthorization();

builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Extensions.TryAdd("traceId", context.HttpContext.TraceIdentifier);
        context.ProblemDetails.Extensions.TryAdd("code", "error");
    };
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    // Local dev-loop convenience only (e.g. `dotnet run` without Compose):
    // migrations still run as a separate job everywhere else.
    // Basket.Api.Tests/BasketApiFactory.cs relies on this block running (it
    // no longer migrates the test database itself) - if this moves or is
    // removed, update that factory too.
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<BasketDbContext>();
    await db.Database.MigrateAsync();
}

app.MapGet("/health/live", () => Results.Ok());
// Default ResultStatusCodes: Healthy/Degraded -> 200, Unhealthy -> 503 - a
// service stays in rotation with an open circuit breaker (Degraded) but
// drops out if its own database is unreachable (Unhealthy), matching docs/04.
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.MapBasketEndpoints();

app.Run();

public partial class Program;
