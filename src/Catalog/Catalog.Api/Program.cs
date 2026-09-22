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

if (app.Environment.IsDevelopment())
{
    // Local dev-loop convenience only (e.g. `dotnet run` without Compose):
    // migrations still run as a separate job everywhere else (ADR-0017,
    // NFR-OPS-04 only exempts non-production). Seeding is FR-CAT-05: dev-only,
    // idempotent.
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    await db.Database.MigrateAsync();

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
