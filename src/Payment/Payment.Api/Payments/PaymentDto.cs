namespace Payment.Api.Payments;

// payment.openapi.yaml components.schemas.Payment / Money.
public sealed record PaymentDto(
    Guid Id,
    Guid OrderId,
    string Status,
    string? FailureReason,
    MoneyDto Amount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record MoneyDto(string Amount, string Currency);
