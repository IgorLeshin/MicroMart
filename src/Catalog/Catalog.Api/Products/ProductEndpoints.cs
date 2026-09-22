using Catalog.Application.Products;
using FluentValidation;

namespace Catalog.Api.Products;

public static class ProductEndpoints
{
    public static IEndpointRouteBuilder MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/products");

        group.MapGet("/", ListProducts);
        group.MapGet("/{id:guid}", GetProductById);

        return app;
    }

    private static async Task<IResult> ListProducts(
        int? page,
        int? pageSize,
        Guid? categoryId,
        ListProductsHandler handler,
        IValidator<ListProductsQuery> validator,
        CancellationToken cancellationToken)
    {
        var query = new ListProductsQuery(page ?? 1, pageSize ?? 20, categoryId);
        var validationResult = await validator.ValidateAsync(query, cancellationToken);
        if (!validationResult.IsValid)
        {
            return Results.ValidationProblem(validationResult.ToDictionary());
        }

        var result = await handler.HandleAsync(query, cancellationToken);
        return Results.Ok(result.ToDto());
    }

    private static async Task<IResult> GetProductById(Guid id, GetProductByIdHandler handler, CancellationToken cancellationToken)
    {
        var product = await handler.HandleAsync(id, cancellationToken);
        if (product is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Product not found",
                extensions: new Dictionary<string, object?> { ["code"] = "catalog.product.not_found" });
        }

        return Results.Ok(product.ToDto());
    }
}
