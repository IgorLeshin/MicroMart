using Inventory.Application;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Api.Stock;

public static class StockEndpoints
{
    // The whole API is admin-only (inventory.openapi.yaml's top-level
    // `security: [bearerAuth: [admin]]`) - unlike Catalog/Order, there is no
    // per-route mix of anonymous/any-valid-token/admin-only endpoints here.
    public static IEndpointRouteBuilder MapStockEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/stock").RequireAuthorization(AdminAuthorization.PolicyName);

        group.MapGet("/", ListStock);
        group.MapGet("/{productId:guid}", GetStock);
        group.MapPut("/{productId:guid}", SetStock);

        return app;
    }

    private static async Task<IResult> ListStock(
        [FromQuery] string[]? productId, ListStockHandler handler, CancellationToken cancellationToken)
    {
        var (ids, errors) = ParseProductIds(productId);
        if (ids is null)
        {
            return Results.ValidationProblem(errors);
        }

        var stocks = await handler.HandleAsync(ids, cancellationToken);
        return Results.Ok(new StockListDto(stocks.Select(s => s.ToDto()).ToList()));
    }

    // Bound as strings and parsed here, not Guid[], for the reason Order's
    // ListOrders gives: a malformed id must be a 400, not dropped silently.
    // The cap counts distinct ids - repeats count once (inventory.openapi.yaml).
    private static (HashSet<Guid>? Ids, Dictionary<string, string[]> Errors) ParseProductIds(string[]? raw)
    {
        var ids = new HashSet<Guid>();
        foreach (var value in raw ?? [])
        {
            if (!Guid.TryParse(value, out var id))
            {
                return (null, Error("Every 'productId' must be a UUID."));
            }

            ids.Add(id);
            if (ids.Count > ListStockHandler.MaxProductIds)
            {
                return (null, Error($"At most {ListStockHandler.MaxProductIds} distinct 'productId' values are allowed."));
            }
        }

        return ids.Count == 0 ? (null, Error("At least one 'productId' is required.")) : (ids, []);

        static Dictionary<string, string[]> Error(string message) => new() { ["productId"] = [message] };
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
