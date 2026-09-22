using Catalog.Domain;

namespace Catalog.Domain.Tests;

public class MoneyTests
{
    [Fact]
    public void Create_WithValidAmountAndCurrency_NormalizesCurrencyToUpperCase()
    {
        var money = Money.Create(12.50m, "eur");

        money.Amount.ShouldBe(12.50m);
        money.Currency.ShouldBe("EUR");
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(-100)]
    public void Create_WithNegativeAmount_Throws(decimal amount)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Money.Create(amount, "EUR"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("123")]
    [InlineData("EU1")]
    [InlineData(" EU")]
    public void Create_WithInvalidCurrencyCode_Throws(string currency)
    {
        Should.Throw<ArgumentException>(() => Money.Create(10m, currency));
    }

    [Fact]
    public void Create_TrimsWhitespaceAroundCurrency()
    {
        var money = Money.Create(10m, " EUR ");

        money.Currency.ShouldBe("EUR");
    }
}
