using Inventory.Application;

namespace Inventory.Api.Reservations;

public static class ReservationEndpoints
{
    // Admin-only like the rest of this API (inventory.openapi.yaml top-level
    // security): a support view of what the saga did to stock for one order.
    public static IEndpointRouteBuilder MapReservationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/api/v1/reservations")
            .RequireAuthorization(AdminAuthorization.PolicyName)
            .MapGet("/{orderId:guid}", GetReservation);

        return app;
    }

    private static async Task<IResult> GetReservation(Guid orderId, GetReservationHandler handler, CancellationToken cancellationToken)
    {
        var reservation = await handler.HandleAsync(orderId, cancellationToken);
        return reservation is null ? ReservationNotFound() : Results.Ok(reservation.ToDto());
    }

    // 404 also for a rejected reservation: nothing is stored for a rejection
    // (inventory.openapi.yaml), Order holds that outcome as Cancelled/OutOfStock.
    private static IResult ReservationNotFound() =>
        Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Reservation not found",
            extensions: new Dictionary<string, object?> { ["code"] = "inventory.reservation.not_found" });
}
