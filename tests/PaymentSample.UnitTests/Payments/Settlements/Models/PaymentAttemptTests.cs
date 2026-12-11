using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.UnitTests.Payments.Settlements.Models;

public sealed class PaymentAttemptTests
{
    private static Money Pln(decimal value) => new(value, Currency.PLN);

    private static PaymentAttempt Create(
        Guid? paymentAttemptId = null,
        Guid? orderId = null) =>
        new(
            paymentAttemptId ?? Guid.NewGuid(),
            orderId ?? Guid.NewGuid(),
            PaymentProvider.Przelewy24,
            Pln(50m));

    [Theory]
    [InlineData("paymentAttemptId")]
    [InlineData("orderId")]
    public void EmptyIdentifier_IsRejected(string parameter)
    {
        var exception = Assert.Throws<ArgumentException>(() => parameter switch
        {
            "paymentAttemptId" => Create(paymentAttemptId: Guid.Empty),
            _ => Create(orderId: Guid.Empty),
        });

        Assert.Equal(parameter, exception.ParamName);
    }

    [Fact]
    public void MissingProviderOrAmount_IsRejected()
    {
        var withoutProvider = Assert.Throws<ArgumentNullException>(
            () => new PaymentAttempt(Guid.NewGuid(), Guid.NewGuid(), null!, Pln(50m)));
        var withoutAmount = Assert.Throws<ArgumentNullException>(
            () => new PaymentAttempt(Guid.NewGuid(), Guid.NewGuid(), PaymentProvider.PayU, null!));

        Assert.Equal("provider", withoutProvider.ParamName);
        Assert.Equal("amount", withoutAmount.ParamName);
    }

    [Fact]
    public void Matches_SameProviderAndAmount()
    {
        Assert.True(Create().Matches(PaymentProvider.Przelewy24, Pln(50.000m)));
    }

    [Fact]
    public void Matches_IsFalseForAnotherProvider()
    {
        Assert.False(Create().Matches(PaymentProvider.PayU, Pln(50m)));
    }

    [Fact]
    public void Matches_IsFalseForAnotherAmount()
    {
        Assert.False(Create().Matches(PaymentProvider.Przelewy24, Pln(50.01m)));
    }

    [Fact]
    public void Matches_RejectsMissingProviderOrAmount()
    {
        Assert.Throws<ArgumentNullException>(() => Create().Matches(null!, Pln(50m)));
        Assert.Throws<ArgumentNullException>(() => Create().Matches(PaymentProvider.Przelewy24, null!));
    }
}
