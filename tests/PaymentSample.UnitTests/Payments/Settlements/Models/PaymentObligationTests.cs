using System.Globalization;
using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.UnitTests.Payments.Settlements.Models;

public sealed class PaymentObligationTests
{
    private static Money Pln(decimal value) => new(value, Currency.PLN);

    private static PaymentObligation Create(Guid? orderId = null) => new(orderId ?? Guid.NewGuid(), Pln(50m));

    [Fact]
    public void EmptyOrderId_IsRejected()
    {
        var exception = Assert.Throws<ArgumentException>(() => Create(orderId: Guid.Empty));

        Assert.Equal("orderId", exception.ParamName);
    }

    [Fact]
    public void MissingAmount_IsRejected()
    {
        var exception = Assert.Throws<ArgumentNullException>(() => new PaymentObligation(Guid.NewGuid(), null!));

        Assert.Equal("amount", exception.ParamName);
    }

    [Fact]
    public void Matches_TheSameAmount()
    {
        Assert.True(Create().Matches(Pln(50.000m)));
    }

    [Theory]
    [InlineData("50.01")]
    [InlineData("49.99")]
    public void Matches_IsFalseForAnotherAmount(string value)
    {
        Assert.False(Create().Matches(Pln(decimal.Parse(value, CultureInfo.InvariantCulture))));
    }

    [Fact]
    public void Matches_RejectsMissingAmount()
    {
        Assert.Throws<ArgumentNullException>(() => Create().Matches(null!));
    }
}
