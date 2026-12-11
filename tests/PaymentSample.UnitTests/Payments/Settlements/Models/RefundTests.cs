using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.UnitTests.Payments.Settlements.Models;

public sealed class RefundTests
{
    private static RecordedPayment Overpayment(decimal amount) => Payment(PaymentOutcome.Overpayment, amount);

    private static RecordedPayment Payment(PaymentOutcome outcome, decimal amount) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            PaymentProvider.PayU,
            ProviderTransactionId.Create("TX-002"),
            new Money(amount, Currency.PLN),
            outcome,
            DomainTestData.UtcTime);

    [Fact]
    public void ForOverpayment_CreatesPendingRefundOfTheFullAmountOfThePayment()
    {
        const decimal amount = 50.5m;
        var payment = Overpayment(amount);
        var refundId = Guid.NewGuid();

        var refund = Refund.ForOverpayment(payment, refundId, DomainTestData.UtcTime);

        Assert.Equal(refundId, refund.RefundId);
        Assert.Equal(payment.PaymentId, refund.PaymentId);
        Assert.Equal(payment.Amount, refund.Amount);
        Assert.Same(RefundStatus.Pending, refund.Status);
        Assert.Equal(DomainTestData.UtcTime, refund.CreatedDateTimeUtc);
    }

    [Fact]
    public void ForOverpayment_RejectsEmptyRefundId()
    {
        var exception = Assert.Throws<ArgumentException>(
            () => Refund.ForOverpayment(Overpayment(50m), Guid.Empty, DomainTestData.UtcTime));

        Assert.Equal("refundId", exception.ParamName);
    }

    [Theory]
    [MemberData(nameof(DomainTestData.NonUtcKinds), MemberType = typeof(DomainTestData))]
    public void ForOverpayment_RejectsNonUtcCreatedTime(DateTimeKind kind)
    {
        var exception = Assert.Throws<ArgumentException>(
            () => Refund.ForOverpayment(Overpayment(50m), Guid.NewGuid(), DomainTestData.TimeOfKind(kind)));

        Assert.Equal("createdDateTimeUtc", exception.ParamName);
    }

    [Fact]
    public void ForOverpayment_RejectsMissingPayment()
    {
        Assert.Throws<ArgumentNullException>(
            () => Refund.ForOverpayment(null!, Guid.NewGuid(), DomainTestData.UtcTime));
    }

    [Fact]
    public void ForOverpayment_RejectsSettledPayment()
    {
        var settled = Payment(PaymentOutcome.Settled, 50m);

        var exception = Assert.Throws<ArgumentException>(
            () => Refund.ForOverpayment(settled, Guid.NewGuid(), DomainTestData.UtcTime));

        Assert.Equal("payment", exception.ParamName);
    }
}
