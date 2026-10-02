namespace Payment.Domain.Tests;

public sealed class MoneyTests
{
    [Fact]
    public void Create_NormalizesCurrency() =>
        Money.Create(1.00m, " eur ").Currency.ShouldBe("EUR");

    [Fact]
    public void Create_WithNegativeAmount_Throws() =>
        Should.Throw<ArgumentOutOfRangeException>(() => Money.Create(-0.01m, "EUR"));

    [Theory]
    [InlineData("")]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("E1R")]
    public void Create_WithInvalidCurrency_Throws(string currency) =>
        Should.Throw<ArgumentException>(() => Money.Create(1.00m, currency));
}
