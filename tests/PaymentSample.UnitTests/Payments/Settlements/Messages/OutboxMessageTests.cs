using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Messages;
using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.UnitTests.Payments.Settlements.Messages;

public sealed class OutboxMessageTests
{
    private static RecordedPayment Payment(PaymentOutcome outcome) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            PaymentProvider.PayU,
            ProviderTransactionId.Create("TX-001"),
            new Money(50m, Currency.PLN),
            outcome,
            DomainTestData.UtcTime);

    [Fact]
    public void PaymentSettled_CarriesOrderAndPayment()
    {
        var payment = Payment(PaymentOutcome.Settled);
        var messageId = Guid.NewGuid();

        var message = PaymentSettled.For(payment, messageId, DomainTestData.UtcTime);

        Assert.Equal(messageId, message.MessageId);
        Assert.Equal(payment.OrderId, message.OrderId);
        Assert.Equal(payment.PaymentId, message.PaymentId);
        Assert.Equal(DomainTestData.UtcTime, message.CreatedDateTimeUtc);
    }

    [Fact]
    public void PaymentSettled_RejectsOverpayment()
    {
        var exception = Assert.Throws<ArgumentException>(
            () => PaymentSettled.For(Payment(PaymentOutcome.Overpayment), Guid.NewGuid(), DomainTestData.UtcTime));

        Assert.Equal("payment", exception.ParamName);
    }

    // The envelope is validated by the OutboxMessage base, so one message type covers every type.
    [Fact]
    public void Envelope_RejectsEmptyMessageId()
    {
        var exception = Assert.Throws<ArgumentException>(
            () => PaymentSettled.For(Payment(PaymentOutcome.Settled), Guid.Empty, DomainTestData.UtcTime));

        Assert.Equal("messageId", exception.ParamName);
    }

    [Theory]
    [MemberData(nameof(DomainTestData.NonUtcKinds), MemberType = typeof(DomainTestData))]
    public void Envelope_RejectsNonUtcTime(DateTimeKind kind)
    {
        var exception = Assert.Throws<ArgumentException>(
            () => PaymentSettled.For(Payment(PaymentOutcome.Settled), Guid.NewGuid(), DomainTestData.TimeOfKind(kind)));

        Assert.Equal("createdDateTimeUtc", exception.ParamName);
    }

    [Fact]
    public void ExecuteRefund_CarriesOrderOfPaymentAndRefund()
    {
        var payment = Payment(PaymentOutcome.Overpayment);
        var refund = Refund.ForOverpayment(payment, Guid.NewGuid(), DomainTestData.UtcTime);
        var messageId = Guid.NewGuid();

        var message = ExecuteRefund.For(payment, refund, messageId, DomainTestData.UtcTime);

        Assert.Equal(messageId, message.MessageId);
        Assert.Equal(payment.OrderId, message.OrderId);
        Assert.Equal(refund.RefundId, message.RefundId);
        Assert.Equal(DomainTestData.UtcTime, message.CreatedDateTimeUtc);
    }

    [Fact]
    public void ExecuteRefund_RejectsRefundOfAnotherPayment()
    {
        var refund = Refund.ForOverpayment(Payment(PaymentOutcome.Overpayment), Guid.NewGuid(), DomainTestData.UtcTime);

        var exception = Assert.Throws<ArgumentException>(
            () => ExecuteRefund.For(Payment(PaymentOutcome.Overpayment), refund, Guid.NewGuid(), DomainTestData.UtcTime));

        Assert.Equal("refund", exception.ParamName);
    }
}
