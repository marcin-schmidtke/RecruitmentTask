using PaymentSample.Core.Payments;

namespace PaymentSample.UnitTests.Payments;

public sealed class PaymentAmountRulesTests
{
    [Theory]
    [MemberData(nameof(DomainTestData.ValidAmounts), MemberType = typeof(DomainTestData))]
    public void IsValid_ReturnsTrueForPositiveAmountExactToSecondDecimalPlaceWithinRange(decimal amount)
    {
        Assert.True(PaymentAmountRules.IsValid(amount));
    }

    [Theory]
    [MemberData(nameof(DomainTestData.InvalidAmounts), MemberType = typeof(DomainTestData))]
    public void IsValid_ReturnsFalseForNonPositiveOutOfRangeOrBeyondSecondDecimalPlace(decimal amount)
    {
        Assert.False(PaymentAmountRules.IsValid(amount));
    }

    [Theory]
    [InlineData("50", "50.00")]
    [InlineData("50.0", "50.00")]
    [InlineData("50.00", "50.00")]
    [InlineData("50.000", "50.00")]
    [InlineData("0.01", "0.01")]
    [InlineData("50.5", "50.50")]
    [InlineData("9999999999999999.99", "9999999999999999.99")]
    public void Normalize_ReturnsSameValueWithScale2(string input, string expected)
    {
        var amount = decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture);

        var normalized = PaymentAmountRules.Normalize(amount);

        Assert.Equal(amount, normalized);
        Assert.Equal(2, normalized.Scale);
        Assert.Equal(expected, normalized.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [MemberData(nameof(DomainTestData.InvalidAmounts), MemberType = typeof(DomainTestData))]
    public void Normalize_RejectsInvalidAmountInsteadOfRounding(decimal amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PaymentAmountRules.Normalize(amount));
    }

    [Fact]
    public void Normalize_ReportsGivenParameterName()
    {
        var withoutName = Assert.Throws<ArgumentOutOfRangeException>(() => PaymentAmountRules.Normalize(0m));
        var withName = Assert.Throws<ArgumentOutOfRangeException>(() => PaymentAmountRules.Normalize(0m, "Amount"));

        Assert.Equal("value", withoutName.ParamName);
        Assert.Equal("Amount", withName.ParamName);
    }
}
