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
        string? page,
        string? pageSize,
        string? categoryId,
        ListProductsHandler handler,
        IValidator<ListProductsQuery> validator,
        CancellationToken cancellationToken)
    {
        // Bound as strings and parsed explicitly, not as int?/Guid?: ASP.NET Core
        // binds a nullable query parameter to null when parsing fails, silently -
        // "page=abc" would become the default 1 instead of a 400, and a malformed
        // categoryId would silently mean "no filter" instead of a rejected request.
        var parseErrors = new Dictionary<string, string[]>();

        var parsedPage = 1;
        if (page is not null && !int.TryParse(page, out parsedPage))
        {
            parseErrors["page"] = ["'page' must be an integer."];
        }

        var parsedPageSize = 20;
        if (pageSize is not null && !int.TryParse(pageSize, out parsedPageSize))
        {
            parseErrors["pageSize"] = ["'pageSize' must be an integer."];
        }

        Guid? parsedCategoryId = null;
        if (categoryId is not null)
        {
            if (Guid.TryParse(categoryId, out var value))
            {
                parsedCategoryId = value;
            }
            else
            {
                parseErrors["categoryId"] = ["'categoryId' must be a GUID."];
            }
        }

        if (parseErrors.Count > 0)
        {
            return Results.ValidationProblem(parseErrors);
        }

        var query = new ListProductsQuery(parsedPage, parsedPageSize, parsedCategoryId);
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
