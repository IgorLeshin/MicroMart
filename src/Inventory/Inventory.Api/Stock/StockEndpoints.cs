using Inventory.Application;
using FluentValidation;

namespace Inventory.Api.Stock;

public static class StockEndpoints
{
    // The whole API is admin-only (inventory.openapi.yaml's top-level
    // `security: [bearerAuth: [admin]]`) - unlike Catalog/Order, there is no
    // per-route mix of anonymous/any-valid-token/admin-only endpoints here.
    public static IEndpointRouteBuilder MapStockEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/stock").RequireAuthorization(AdminAuthorization.PolicyName);

        group.MapGet("/{productId:guid}", GetStock);
        group.MapPut("/{productId:guid}", SetStock);

        return app;
    }

    private static async Task<IResult> GetStock(Guid productId, GetStockHandler handler, CancellationToken cancellationToken)
    {
        var stock = await handler.HandleAsync(productId, cancellationToken);
        return stock is null ? StockNotFound() : Results.Ok(stock.ToDto());
    }

    private static async Task<IResult> SetStock(
        Guid productId,
        StockInputDto request,
        SetStockHandler handler,
        IValidator<SetStockCommand> validator,
        CancellationToken cancellationToken)
    {
        var command = new SetStockCommand(request.Quantity);
        var validationResult = await validator.ValidateAsync(command, cancellationToken);
        if (!validationResult.IsValid)
        {
            return Results.ValidationProblem(validationResult.ToDictionary());
        }

        var stock = await handler.HandleAsync(productId, command, cancellationToken);
        return Results.Ok(stock.ToDto());
    }

    private static IResult StockNotFound() =>
        Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Stock not found",
            extensions: new Dictionary<string, object?> { ["code"] = "inventory.stock.not_found" });
}
