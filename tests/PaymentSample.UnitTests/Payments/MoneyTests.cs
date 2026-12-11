using System.Globalization;
using PaymentSample.Core.Payments;

namespace PaymentSample.UnitTests.Payments;

public sealed class MoneyTests
{
    [Theory]
    [MemberData(nameof(DomainTestData.ValidAmounts), MemberType = typeof(DomainTestData))]
    public void ValidValue_IsKeptWithScale2(decimal value)
    {
        var money = new Money(value, Currency.PLN);

        Assert.Equal(value, money.Value);
        Assert.Equal(PaymentAmountRules.Scale, money.Value.Scale);
        Assert.Same(Currency.PLN, money.Currency);
    }

    [Theory]
    [MemberData(nameof(DomainTestData.InvalidAmounts), MemberType = typeof(DomainTestData))]
    public void InvalidValue_IsRejectedByConstructorAndWith(decimal value)
    {
        var fromConstructor = Assert.Throws<ArgumentOutOfRangeException>(() => new Money(value, Currency.PLN));
        var fromWith = Assert.Throws<ArgumentOutOfRangeException>(() => new Money(50m, Currency.PLN) with { Value = value });

        Assert.Equal(nameof(Money.Value), fromConstructor.ParamName);
        Assert.Equal(nameof(Money.Value), fromWith.ParamName);
    }

    [Fact]
    public void ValueSetByWith_IsNormalizedToScale2()
    {
        var money = new Money(1m, Currency.PLN) with { Value = 50.000m };

        Assert.Equal(PaymentAmountRules.Scale, money.Value.Scale);
    }

    [Fact]
    public void MissingCurrency_IsRejectedByConstructorAndWith()
    {
        Assert.Throws<ArgumentNullException>(() => new Money(50m, null!));
        Assert.Throws<ArgumentNullException>(() => new Money(50m, Currency.PLN) with { Currency = null! });
    }

    [Theory]
    [InlineData("50")]
    [InlineData("50.0")]
    [InlineData("50.000")]
    public void Equality_IgnoresTrailingZeros(string value)
    {
        var money = new Money(decimal.Parse(value, CultureInfo.InvariantCulture), Currency.PLN);

        Assert.Equal(new Money(50.00m, Currency.PLN), money);
        Assert.Equal(new Money(50.00m, Currency.PLN).GetHashCode(), money.GetHashCode());
    }

    [Theory]
    [InlineData("50.01")]
    [InlineData("49.99")]
    public void AnotherValue_IsNotEqualAndNotRounded(string value)
    {
        Assert.NotEqual(
            new Money(50m, Currency.PLN),
            new Money(decimal.Parse(value, CultureInfo.InvariantCulture), Currency.PLN));
    }

    [Fact]
    public void ToString_WritesTheValueWithADecimalPointAndTheCurrency()
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pl-PL");

            Assert.Equal("50.00 PLN", new Money(50m, Currency.PLN).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }
}
