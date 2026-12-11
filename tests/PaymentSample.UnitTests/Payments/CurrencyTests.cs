using PaymentSample.Core.Payments;

namespace PaymentSample.UnitTests.Payments;

public sealed class CurrencyTests
{
    [Fact]
    public void SupportedValues_ContainsOnlyPln()
    {
        Assert.Equal([Currency.PLN], Currency.SupportedValues);
    }

    [Fact]
    public void Pln_IsNamedByItsIsoCode()
    {
        Assert.Equal("PLN", Currency.PLN.Name);
        Assert.Equal("PLN", Currency.PLN.ToString());
    }
}
