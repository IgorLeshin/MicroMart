using System.Security.Claims;
using Order.Application;

namespace Order.Api;

// cancelOrder (FR-ORD-06), completeOrder (FR-ORD-05) and getOrderSaga
// (admin, ADR-0022), order.openapi.yaml. Cancel and complete are
// idempotent: AlreadyInState answers 200 with the current order.
public static class OrderTransitionEndpoints
{
    public static IEndpointRouteBuilder MapOrderTransitionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/orders").RequireAuthorization();

        group.MapPost("/{id:guid}/cancel", CancelOrder);
        group.MapPost("/{id:guid}/complete", CompleteOrder).RequireAuthorization(AdminAuthorization.PolicyName);
        group.MapGet("/{id:guid}/saga", GetOrderSaga).RequireAuthorization(AdminAuthorization.PolicyName);

        return app;
    }

    private static async Task<IResult> CancelOrder(
        Guid id, ClaimsPrincipal caller, CancelOrderHandler handler, CancellationToken cancellationToken)
    {
        var orderCaller = new OrderCaller(CallerId.From(caller), caller.IsInRole(AdminAuthorization.RoleName));
        return ToResult(await handler.HandleAsync(orderCaller, id, cancellationToken));
    }

    private static async Task<IResult> CompleteOrder(Guid id, CompleteOrderHandler handler, CancellationToken cancellationToken) =>
        ToResult(await handler.HandleAsync(id, cancellationToken));

    // 404 also for an order without a saga (final before orchestration,
    // docs/07 "Transition from choreography").
    private static async Task<IResult> GetOrderSaga(Guid id, GetOrderSagaHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(id, cancellationToken) is { } saga
            ? Results.Ok(saga.ToDto())
            : NotFound();

    private static IResult ToResult(TransitionResult result) => result.Status switch
    {
        TransitionStatus.Applied or TransitionStatus.AlreadyInState => Results.Ok(result.Order!.ToDto()),
        TransitionStatus.NotAllowed => Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Invalid status transition",
            detail: $"The order is {result.Order!.Status}.",
            extensions: new Dictionary<string, object?> { ["code"] = "order.status.invalid_transition" }),
        _ => NotFound(),
    };

    private static IResult NotFound() => Results.Problem(
        statusCode: StatusCodes.Status404NotFound,
        title: "Order not found",
        extensions: new Dictionary<string, object?> { ["code"] = "order.not_found" });
}
