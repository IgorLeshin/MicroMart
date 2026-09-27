using System.Security.Claims;
using Basket.Application;
using Basket.Domain;
using Basket.Infrastructure;
using FluentValidation;

namespace Basket.Api;

public static class BasketEndpoints
{
    public static IEndpointRouteBuilder MapBasketEndpoints(this IEndpointRouteBuilder app)
    {
        // Group-level RequireAuthorization: every basket operation needs a
        // caller identity (CallerId.From reads it), there's no anonymous
        // basket route at all (unlike Catalog, which has public GET routes).
        var group = app.MapGroup("/api/v1/basket").RequireAuthorization();

        group.MapGet("/", GetBasket);
        group.MapDelete("/", ClearBasket);
        group.MapPost("/items", AddItem);
        group.MapPut("/items/{productId:guid}", SetItemQuantity);
        group.MapDelete("/items/{productId:guid}", RemoveItem);

        return app;
    }

    private static async Task<IResult> GetBasket(
        ClaimsPrincipal caller, GetBasketHandler handler, ICatalogClient catalogClient, CancellationToken cancellationToken)
    {
        var basket = await handler.HandleAsync(CallerId.From(caller), cancellationToken);
        return Results.Ok(await basket.ToEnrichedDtoAsync(catalogClient, cancellationToken));
    }

    // FR-BSK-04: called by Order right after it snapshots the basket at
    // checkout. Always 204 (ClearBasketHandler never fails/404s) - no
    // enrichment needed for an empty result.
    private static async Task<IResult> ClearBasket(ClaimsPrincipal caller, ClearBasketHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(CallerId.From(caller), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> AddItem(
        ClaimsPrincipal caller,
        AddBasketItemRequest request,
        AddBasketItemHandler handler,
        IValidator<AddBasketItemCommand> validator,
        ICatalogClient catalogClient,
        CancellationToken cancellationToken)
    {
        var command = new AddBasketItemCommand(request.ProductId, request.Quantity);
        var validationResult = await validator.ValidateAsync(command, cancellationToken);
        if (!validationResult.IsValid)
        {
            return Results.ValidationProblem(validationResult.ToDictionary());
        }

        var basket = await handler.HandleAsync(CallerId.From(caller), command, cancellationToken);
        return basket is null ? QuantityLimitExceeded() : Results.Ok(await basket.ToEnrichedDtoAsync(catalogClient, cancellationToken));
    }

    private static async Task<IResult> SetItemQuantity(
        Guid productId,
        ClaimsPrincipal caller,
        SetBasketItemQuantityRequest request,
        SetBasketItemQuantityHandler handler,
        IValidator<SetBasketItemQuantityCommand> validator,
        ICatalogClient catalogClient,
        CancellationToken cancellationToken)
    {
        var command = new SetBasketItemQuantityCommand(request.Quantity);
        var validationResult = await validator.ValidateAsync(command, cancellationToken);
        if (!validationResult.IsValid)
        {
            return Results.ValidationProblem(validationResult.ToDictionary());
        }

        var basket = await handler.HandleAsync(CallerId.From(caller), productId, command, cancellationToken);
        return basket is null ? ItemNotFound() : Results.Ok(await basket.ToEnrichedDtoAsync(catalogClient, cancellationToken));
    }

    private static async Task<IResult> RemoveItem(
        Guid productId,
        ClaimsPrincipal caller,
        RemoveBasketItemHandler handler,
        ICatalogClient catalogClient,
        CancellationToken cancellationToken)
    {
        var basket = await handler.HandleAsync(CallerId.From(caller), productId, cancellationToken);
        return basket is null ? ItemNotFound() : Results.Ok(await basket.ToEnrichedDtoAsync(catalogClient, cancellationToken));
    }

    private static IResult ItemNotFound() =>
        Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Basket item not found",
            extensions: new Dictionary<string, object?> { ["code"] = "basket.item.not_found" });

    private static IResult QuantityLimitExceeded() =>
        Results.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "Basket item quantity limit exceeded",
            detail: $"This product's quantity in the basket cannot exceed {QuantityLimits.Max}.",
            extensions: new Dictionary<string, object?> { ["code"] = "basket.item.quantity_exceeded" });
}
