using System.Globalization;
using Payment.Domain;

namespace Payment.Api.Payments;

public static class PaymentMappingExtensions
{
    public static PaymentDto ToDto(this OrderPayment payment) => new(
        payment.Id,
        payment.OrderId,
        payment.Status.ToString(),
        payment.FailureReason?.ToString(),
        new MoneyDto(payment.Amount.Amount.ToString("F2", CultureInfo.InvariantCulture), payment.Amount.Currency),
        payment.CreatedAt,
        payment.UpdatedAt);
}
