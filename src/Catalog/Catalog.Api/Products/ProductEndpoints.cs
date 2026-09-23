using System.Security.Claims;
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
        group.MapPost("/{id:guid}/hide", HideProduct).RequireAuthorization(AdminAuthorization.PolicyName);
        group.MapPost("/{id:guid}/show", ShowProduct).RequireAuthorization(AdminAuthorization.PolicyName);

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

    private static async Task<IResult> GetProductById(
        Guid id, ClaimsPrincipal caller, GetProductByIdHandler handler, CancellationToken cancellationToken)
    {
        var product = await handler.HandleAsync(id, cancellationToken);
        if (product is null)
        {
            return ProductNotFound();
        }

        // A hidden product doesn't exist for anyone except an admin (the one
        // who can un-hide it) - 404, not 403, so a hidden product's id isn't
        // even confirmed to exist to someone without the role. Guid.
        // CreateVersion7 ids are time-ordered, not secret, so "not filtered"
        // here would have meant "publicly linkable" for a product the
        // business deliberately pulled from sale.
        if (!product.IsVisible && !caller.IsInRole(AdminAuthorization.RoleName))
        {
            return ProductNotFound();
        }

        return Results.Ok(product.ToDto());
    }

    private static async Task<IResult> HideProduct(Guid id, HideProductHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(id, cancellationToken) ? Results.NoContent() : ProductNotFound();

    private static async Task<IResult> ShowProduct(Guid id, ShowProductHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(id, cancellationToken) ? Results.NoContent() : ProductNotFound();

    private static IResult ProductNotFound() =>
        Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Product not found",
            extensions: new Dictionary<string, object?> { ["code"] = "catalog.product.not_found" });
}
