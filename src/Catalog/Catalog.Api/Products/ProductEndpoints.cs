using System.Globalization;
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
        group.MapPost("/", CreateProduct).RequireAuthorization(AdminAuthorization.PolicyName);
        group.MapPost("/batch", BatchGetProducts).RequireAuthorization();
        group.MapGet("/{id:guid}", GetProductById);
        group.MapPut("/{id:guid}", UpdateProduct).RequireAuthorization(AdminAuthorization.PolicyName);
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

    // FR-CAT-06: security is "any valid token" (RequireAuthorization() above,
    // no admin policy) - Basket/Order call this with a Client Credentials
    // token (ADR-0014), not a user's. request is nullable/ProductIds is
    // nullable for the same reason ProductInputDto's price is checked
    // explicitly elsewhere in this file: a missing/null JSON field binds to
    // null at runtime regardless of the declared non-nullable record shape.
    private static async Task<IResult> BatchGetProducts(
        BatchGetProductsRequestDto? request,
        BatchGetProductsHandler handler,
        IValidator<BatchGetProductsQuery> validator,
        CancellationToken cancellationToken)
    {
        var query = new BatchGetProductsQuery(request?.ProductIds ?? []);
        var validationResult = await validator.ValidateAsync(query, cancellationToken);
        if (!validationResult.IsValid)
        {
            return Results.ValidationProblem(validationResult.ToDictionary());
        }

        var products = await handler.HandleAsync(query, cancellationToken);
        return Results.Ok(products.Select(p => p.ToSummaryDto()).ToList());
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

    private static async Task<IResult> CreateProduct(
        ProductInputDto request, CreateProductHandler handler, IValidator<CreateProductCommand> validator, CancellationToken cancellationToken)
    {
        if (!TryParsePrice(request.Price, out var amount, out var priceError))
        {
            return priceError;
        }

        var command = new CreateProductCommand(request.Name, request.Description, amount, request.Price.Currency, request.ImageUrl, request.CategoryId);
        var validationResult = await validator.ValidateAsync(command, cancellationToken);
        if (!validationResult.IsValid)
        {
            return Results.ValidationProblem(validationResult.ToDictionary());
        }

        var product = await handler.HandleAsync(command, cancellationToken);
        return Results.Created($"/api/v1/products/{product.Id}", product.ToDto());
    }

    private static async Task<IResult> UpdateProduct(
        Guid id, ProductInputDto request, EditProductHandler handler, IValidator<EditProductCommand> validator, CancellationToken cancellationToken)
    {
        if (!TryParsePrice(request.Price, out var amount, out var priceError))
        {
            return priceError;
        }

        var command = new EditProductCommand(request.Name, request.Description, amount, request.Price.Currency, request.ImageUrl, request.CategoryId);
        var validationResult = await validator.ValidateAsync(command, cancellationToken);
        if (!validationResult.IsValid)
        {
            return Results.ValidationProblem(validationResult.ToDictionary());
        }

        var product = await handler.HandleAsync(id, command, cancellationToken);
        return product is null ? ProductNotFound() : Results.Ok(product.ToDto());
    }

    // Amount arrives as a string (06-api-and-event-conventions.md: avoids
    // floating-point rounding), so it needs its own parse step before the
    // rest of the command can even reach the validator - same reasoning as
    // ListProducts' explicit page/pageSize/categoryId parsing above.
    //
    // price is typed as the non-nullable MoneyDto, but nothing about minimal
    // API JSON body binding actually guarantees that at runtime - a request
    // missing the "price" key (or with "price": null) binds it to null with
    // no framework-level rejection (code-reviewer/security-reviewer both
    // caught this: it used to NRE into a generic 500 instead of the 400 the
    // contract promises for a missing required field).
    private static bool TryParsePrice(MoneyDto? price, out decimal amount, out IResult error)
    {
        if (price is null)
        {
            amount = default;
            error = Results.ValidationProblem(new Dictionary<string, string[]> { ["price"] = ["'price' is required."] });
            return false;
        }

        if (decimal.TryParse(price.Amount, NumberStyles.Number, CultureInfo.InvariantCulture, out amount))
        {
            error = null!;
            return true;
        }

        error = Results.ValidationProblem(new Dictionary<string, string[]> { ["price.amount"] = ["'price.amount' must be a decimal number."] });
        return false;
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
