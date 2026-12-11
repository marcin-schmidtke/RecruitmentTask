using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.UnitTests.Payments;

/// <summary>
/// The stored codes are a contract with the database: its domains allow exactly these codes, and reading maps them
/// back strictly.
/// </summary>
public sealed class DictionaryCodeTests
{
    [Fact]
    public void Codes_AreTheOnesTheDatabaseAllows()
    {
        Assert.Equal([(short)985], Currency.SupportedValues.Select(value => value.Code));
        Assert.Equal([(short)1, (short)2], PaymentProvider.SupportedValues.Select(value => value.Code));
        Assert.Equal([(short)1, (short)2], PaymentOutcome.SupportedValues.Select(value => value.Code));
        Assert.Equal([(short)1], RefundStatus.SupportedValues.Select(value => value.Code));
    }

    [Fact]
    public void Names_AreTheOnesWrittenToLogs()
    {
        Assert.Equal(["PLN"], Currency.SupportedValues.Select(value => value.Name));
        Assert.Equal(["PayU", "Przelewy24"], PaymentProvider.SupportedValues.Select(value => value.Name));
        Assert.Equal(["Settled", "Overpayment"], PaymentOutcome.SupportedValues.Select(value => value.Name));
        Assert.Equal(["Pending"], RefundStatus.SupportedValues.Select(value => value.Name));
    }

    [Fact]
    public void FromCode_ReturnsThePredefinedInstance()
    {
        Assert.Same(Currency.PLN, Currency.FromCode(985));
        Assert.Same(PaymentProvider.PayU, PaymentProvider.FromCode(1));
        Assert.Same(PaymentProvider.Przelewy24, PaymentProvider.FromCode(2));
        Assert.Same(PaymentOutcome.Settled, PaymentOutcome.FromCode(1));
        Assert.Same(PaymentOutcome.Overpayment, PaymentOutcome.FromCode(2));
        Assert.Same(RefundStatus.Pending, RefundStatus.FromCode(1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(-1)]
    public void FromCode_RejectsAnUnknownCode(short code)
    {
        Assert.Equal("code", Assert.Throws<ArgumentException>(() => PaymentProvider.FromCode(code)).ParamName);
        Assert.Throws<ArgumentException>(() => PaymentOutcome.FromCode(code));
        Assert.Throws<ArgumentException>(() => RefundStatus.FromCode(code));
        Assert.Throws<ArgumentException>(() => Currency.FromCode(code));
    }
}
