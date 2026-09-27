using System.Security.Claims;
using Order.Application;

namespace Order.Api;

public static class OrderEndpoints
{
    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/orders").RequireAuthorization();

        group.MapPost("/", CreateOrder);

        return app;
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

        var order = result.Order!;
        return Results.Created($"/api/v1/orders/{order.Id}", order.ToDto());
    }

    private static IResult BusinessRuleProblem(string code, string detail) =>
        Results.Problem(
            statusCode: StatusCodes.Status422UnprocessableEntity,
            title: "Business rule violation",
            detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}
