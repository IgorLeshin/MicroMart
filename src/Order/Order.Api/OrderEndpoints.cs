using System.Security.Claims;
using Order.Application;
using Order.Domain;
using FluentValidation;

namespace Order.Api;

public static class OrderEndpoints
{
    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/orders").RequireAuthorization();

        group.MapPost("/", CreateOrder);
        group.MapGet("/", ListOrders);
        group.MapGet("/{id:guid}", GetOrderById);

        return app;
    }

    private static async Task<IResult> ListOrders(
        string? page,
        string? pageSize,
        string? scope,
        string? status,
        ClaimsPrincipal caller,
        ListOrdersHandler handler,
        IValidator<ListOrdersQuery> validator,
        CancellationToken cancellationToken)
    {
        var (query, parseErrors) = ParseListQuery(page, pageSize, scope, status);
        if (query is null)
        {
            return Results.ValidationProblem(parseErrors);
        }

        var validationResult = await validator.ValidateAsync(query, cancellationToken);
        if (!validationResult.IsValid)
        {
            return Results.ValidationProblem(validationResult.ToDictionary());
        }

        var result = await handler.HandleAsync(Caller(caller), query, cancellationToken);
        return result is null ? Results.Forbid() : Results.Ok(result.ToDto());
    }

    // Bound as strings and parsed explicitly, not int?/enum?, for the same
    // reason Catalog's ListProducts does: a malformed "page=abc" or an
    // unknown scope/status must be a 400, not silently fall back to the
    // default. Status must be one of the contract's names - Enum.TryParse
    // alone would also accept "0" or "Paid,Created".
    private static (ListOrdersQuery? Query, Dictionary<string, string[]> Errors) ParseListQuery(
        string? page, string? pageSize, string? scope, string? status)
    {
        var errors = new Dictionary<string, string[]>();

        var parsedPage = 1;
        if (page is not null && !int.TryParse(page, out parsedPage))
        {
            errors["page"] = ["'page' must be an integer."];
        }

        var parsedPageSize = 20;
        if (pageSize is not null && !int.TryParse(pageSize, out parsedPageSize))
        {
            errors["pageSize"] = ["'pageSize' must be an integer."];
        }

        if (scope is not null and not ("mine" or "all"))
        {
            errors["scope"] = ["'scope' must be 'mine' or 'all'."];
        }

        OrderStatus? parsedStatus = null;
        if (status is not null)
        {
            if (Enum.GetNames<OrderStatus>().Contains(status))
            {
                parsedStatus = Enum.Parse<OrderStatus>(status);
            }
            else
            {
                errors["status"] = [$"'status' must be one of: {string.Join(", ", Enum.GetNames<OrderStatus>())}."];
            }
        }

        return errors.Count > 0
            ? (null, errors)
            : (new ListOrdersQuery(parsedPage, parsedPageSize, parsedStatus, AllUsers: scope == "all"), errors);
    }

    private static OrderCaller Caller(ClaimsPrincipal caller) =>
        new(CallerId.From(caller), caller.IsInRole(AdminAuthorization.RoleName));

    private static async Task<IResult> GetOrderById(
        Guid id, ClaimsPrincipal caller, GetOrderByIdHandler handler, CancellationToken cancellationToken)
    {
        var order = await handler.HandleAsync(Caller(caller), id, cancellationToken);
        return order is null ? OrderNotFound() : Results.Ok(order.ToDto());
    }

    private static async Task<IResult> CreateOrder(
        ClaimsPrincipal caller, HttpRequest request, CreateOrderHandler handler, CancellationToken cancellationToken)
    {
        // Bound as a string, not Guid, for the same reason Catalog's
        // ListProducts parses page/pageSize explicitly: a malformed header
        // must be a 400, not silently treated as "missing".
        if (!request.Headers.TryGetValue("Idempotency-Key", out var rawKey)
            || !Guid.TryParse(rawKey.ToString(), out var idempotencyKey))
        {
            return Results.ValidationProblem(
                new Dictionary<string, string[]> { ["Idempotency-Key"] = ["A valid UUID Idempotency-Key header is required."] });
        }

        // Forwarded to Basket as-is (ADR-0014: JWT propagated) - Order never
        // inspects or re-signs it, just relays exactly what Gateway attached.
        var bearerToken = request.Headers.Authorization.ToString();

        var result = await handler.HandleAsync(CallerId.From(caller), bearerToken, idempotencyKey, cancellationToken);

        if (result.Failure is CreateOrderFailureReason.BasketEmpty)
        {
            return BusinessRuleProblem("order.basket.empty", "Cannot place an order from an empty basket.");
        }

        if (result.Failure is CreateOrderFailureReason.ItemUnavailable)
        {
            return BusinessRuleProblem("order.item.unavailable", "One or more basket items are no longer available.");
        }

        if (result.Failure is CreateOrderFailureReason.DependencyUnavailable)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Dependency unavailable",
                detail: "A dependency required to place this order is temporarily unavailable.",
                extensions: new Dictionary<string, object?> { ["code"] = "order.dependency.unavailable" });
        }

        var order = result.Order!;
        return Results.Created($"/api/v1/orders/{order.Id}", order.ToDto());
    }

    private static IResult OrderNotFound() =>
        Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Order not found",
            extensions: new Dictionary<string, object?> { ["code"] = "order.not_found" });

    private static IResult BusinessRuleProblem(string code, string detail) =>
        Results.Problem(
            statusCode: StatusCodes.Status422UnprocessableEntity,
            title: "Business rule violation",
            detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}
