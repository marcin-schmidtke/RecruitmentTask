using PaymentSample.Core.Payments;

namespace PaymentSample.UnitTests.Payments;

public sealed class PaymentProviderTests
{
    [Fact]
    public void SupportedValues_ContainsAllPredefinedProviders()
    {
        Assert.Equal([PaymentProvider.PayU, PaymentProvider.Przelewy24], PaymentProvider.SupportedValues);
    }

    [Fact]
    public void Equality_ComparesCodes()
    {
        Assert.Equal(PaymentProvider.PayU, PaymentProvider.FromCode(PaymentProvider.PayU.Code));
        Assert.True(PaymentProvider.PayU == PaymentProvider.FromCode(1));
        Assert.True(PaymentProvider.PayU != PaymentProvider.Przelewy24);
        Assert.NotEqual(PaymentProvider.PayU, PaymentProvider.Przelewy24);
        Assert.False(PaymentProvider.PayU.Equals(null));
        Assert.Equal(PaymentProvider.PayU.GetHashCode(), PaymentProvider.FromCode(1).GetHashCode());
    }
}
