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

app.MapGet("/health/live", () => Results.Ok());
app.MapGet("/health/ready", async (CatalogDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok() : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

app.MapProductEndpoints();
app.MapCategoryEndpoints();

app.Run();

public partial class Program;
