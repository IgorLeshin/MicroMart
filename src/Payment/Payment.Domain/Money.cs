namespace Payment.Domain;

// Same shape as Order.Domain.Money - a per-service copy, not shared code
// (docs/04: domain types are not shared between services).
public sealed record Money
{
    public decimal Amount { get; }
    public string Currency { get; }

    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public static Money Create(decimal amount, string currency)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Money amount cannot be negative.");
        }

        var trimmedCurrency = currency?.Trim() ?? string.Empty;
        if (trimmedCurrency.Length != 3 || !trimmedCurrency.All(char.IsAsciiLetter))
        {
            throw new ArgumentException("Currency must be a 3-letter ISO 4217 code.", nameof(currency));
        }

        return new Money(amount, trimmedCurrency.ToUpperInvariant());
    }
}
