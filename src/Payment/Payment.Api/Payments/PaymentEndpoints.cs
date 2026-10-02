using Payment.Application;

namespace Payment.Api.Payments;

public static class PaymentEndpoints
{
    // Admin-only like the whole API (payment.openapi.yaml top-level
    // security): a support view of what the saga charged or refunded.
    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/api/v1/payments")
            .RequireAuthorization(AdminAuthorization.PolicyName)
            .MapGet("/{orderId:guid}", GetPayment);

        return app;
    }

    private static async Task<IResult> GetPayment(Guid orderId, GetPaymentHandler handler, CancellationToken cancellationToken)
    {
        var payment = await handler.HandleAsync(orderId, cancellationToken);
        return payment is null ? PaymentNotFound() : Results.Ok(payment.ToDto());
    }

    // No payment yet (order not confirmed) or never (cancelled before
    // order.confirmed reached Payment) - payment.openapi.yaml.
    private static IResult PaymentNotFound() =>
        Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Payment not found",
            extensions: new Dictionary<string, object?> { ["code"] = "payment.not_found" });
}
