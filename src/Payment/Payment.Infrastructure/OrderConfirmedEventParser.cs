using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Payment.Application;
using Payment.Domain;

namespace Payment.Infrastructure;

// Parses order.confirmed (docs/api/events/schemas/order.confirmed.v1.json).
// Only what a charge needs: eventId, orderId and totalAmount. A malformed
// amount is a publisher bug, not a business case: JsonException -> retries
// -> DLQ, no payment.* published; the saga deadline cancels the order
// (docs/07, same as a broken order.created in Inventory).
public static partial class OrderConfirmedEventParser
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ChargePaymentCommand Parse(string json)
    {
        var envelope = JsonSerializer.Deserialize<Envelope>(json, JsonOptions)
            ?? throw new JsonException("order.confirmed payload deserialized to null.");
        var data = envelope.Data ?? throw new JsonException("order.confirmed has no data.");
        RequiredIds.Ensure(envelope.EventId, data.OrderId);
        var total = data.TotalAmount ?? throw new JsonException("order.confirmed has no data.totalAmount.");

        return new ChargePaymentCommand(envelope.EventId, data.OrderId, ToMoney(total));
    }

    // The schema's pattern, checked here rather than trusted: decimal.Parse
    // alone would also accept "1e3", "12.5" or a leading sign. At most 16
    // integer digits - the payments.amount column is numeric(18,2); a larger
    // amount would be charged first and only then fail to save (security
    // review, step 6), leaving a charge with no record.
    private static Money ToMoney(MoneyDto total)
    {
        if (total.Amount is null || !AmountPattern().IsMatch(total.Amount))
        {
            throw new JsonException("data.totalAmount.amount must be a decimal string with two places.");
        }

        try
        {
            var amount = decimal.Parse(total.Amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            return Money.Create(amount, total.Currency ?? string.Empty);
        }
        catch (Exception ex) when (ex is OverflowException or ArgumentException)
        {
            throw new JsonException("data.totalAmount is not a valid amount.", ex);
        }
    }

    [GeneratedRegex(@"^[0-9]{1,16}[.][0-9]{2}\z")]
    private static partial Regex AmountPattern();

    private sealed record Envelope(Guid EventId, DataDto? Data);

    private sealed record DataDto(Guid OrderId, MoneyDto? TotalAmount);

    private sealed record MoneyDto(string? Amount, string? Currency);
}
