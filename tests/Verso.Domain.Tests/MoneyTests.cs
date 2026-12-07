using Verso.Domain.Common;

namespace Verso.Domain.Tests;

public class MoneyTests
{
    [Fact]
    public void Normalizes_the_currency_code()
    {
        var money = new Money(12.50m, " usd ");

        Assert.Equal(12.50m, money.Amount);
        Assert.Equal("USD", money.Currency);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10_000_000_000)]
    public void Rejects_out_of_range_amounts(decimal amount)
    {
        Assert.Throws<DomainRuleException>(() => new Money(amount, "USD"));
    }

    [Fact]
    public void Rejects_more_than_two_decimal_places()
    {
        Assert.Throws<DomainRuleException>(() => new Money(1.005m, "USD"));
    }

    [Theory]
    [InlineData("US")]
    [InlineData("USDX")]
    [InlineData("U$D")]
    [InlineData("")]
    public void Rejects_invalid_currency_codes(string currency)
    {
        var ex = Assert.Throws<DomainRuleException>(() => new Money(1m, currency));
        Assert.Equal("purchasePriceCurrency", ex.Field);
    }
}
