using Catalog.Api.Categories;
using Catalog.Api.Products;
using Catalog.Application.Categories;
using Catalog.Application.Products;
using Catalog.Infrastructure;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Catalog")
    ?? throw new InvalidOperationException("ConnectionStrings:Catalog is not configured.");

builder.Services.AddCatalogInfrastructure(connectionString);
builder.Services.AddScoped<ListProductsHandler>();
builder.Services.AddScoped<GetProductByIdHandler>();
builder.Services.AddScoped<ListCategoriesHandler>();
builder.Services.AddScoped<IValidator<ListProductsQuery>, ListProductsQueryValidator>();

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

// Two independent gates, deliberately not one shared `if`: migrate and seed
// are different concerns with different risk if this is ever widened past
// Development (e.g. to a shared Staging env). Migrating on startup with no
// cross-replica coordination is the anti-pattern ADR-0017/NFR-OPS-04 avoids
// via a separate migrator job; seeding is harmless even if run twice
// (idempotent - see CatalogSeeder), but should stay just as narrowly scoped.
if (app.Environment.IsDevelopment())
{
    // Local dev-loop convenience only (e.g. `dotnet run` without Compose):
    // migrations still run as a separate job everywhere else.
    // Catalog.Api.Tests/CatalogApiFactory.cs relies on this block running (it
    // no longer migrates the test database itself) - if this moves or is
    // removed, update that factory too, or Api tests will fail with
    // "relation does not exist" instead of a clear signal.
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    await db.Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
    // FR-CAT-05: dev-only, idempotent initial data.
    using var scope = app.Services.CreateScope();
    var seeder = scope.ServiceProvider.GetRequiredService<CatalogSeeder>();
    await seeder.SeedAsync(CancellationToken.None);
}

app.MapGet("/health/live", () => Results.Ok());
app.MapGet("/health/ready", async (CatalogDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok() : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

app.MapProductEndpoints();
app.MapCategoryEndpoints();

app.Run();

public partial class Program;
