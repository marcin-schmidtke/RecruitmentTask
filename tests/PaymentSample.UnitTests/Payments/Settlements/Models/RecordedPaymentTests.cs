using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.UnitTests.Payments.Settlements.Models;

public sealed class RecordedPaymentTests
{
    private static RecordedPayment Create(
        Guid? paymentId = null,
        Guid? paymentAttemptId = null,
        Guid? orderId = null,
        DateTime? recordedDateTimeUtc = null) =>
        new(
            paymentId ?? Guid.NewGuid(),
            paymentAttemptId ?? Guid.NewGuid(),
            orderId ?? Guid.NewGuid(),
            PaymentProvider.PayU,
            ProviderTransactionId.Create("TX-001"),
            new Money(50m, Currency.PLN),
            PaymentOutcome.Settled,
            recordedDateTimeUtc ?? DomainTestData.UtcTime);

    private static RecordedPayment CreateWith(
        PaymentProvider? provider = null,
        ProviderTransactionId? transactionId = null,
        Money? amount = null,
        PaymentOutcome? outcome = null) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            provider!,
            transactionId!,
            amount!,
            outcome!,
            DomainTestData.UtcTime);

    [Theory]
    [MemberData(nameof(DomainTestData.NonUtcKinds), MemberType = typeof(DomainTestData))]
    public void NonUtcRecordedTime_IsRejected(DateTimeKind kind)
    {
        var exception = Assert.Throws<ArgumentException>(
            () => Create(recordedDateTimeUtc: DomainTestData.TimeOfKind(kind)));

        Assert.Equal("recordedDateTimeUtc", exception.ParamName);
    }

    [Theory]
    [InlineData("paymentId")]
    [InlineData("paymentAttemptId")]
    [InlineData("orderId")]
    public void EmptyIdentifier_IsRejected(string parameter)
    {
        var exception = Assert.Throws<ArgumentException>(() => parameter switch
        {
            "paymentId" => Create(paymentId: Guid.Empty),
            "paymentAttemptId" => Create(paymentAttemptId: Guid.Empty),
            _ => Create(orderId: Guid.Empty),
        });

        Assert.Equal(parameter, exception.ParamName);
    }

    [Theory]
    [InlineData("provider")]
    [InlineData("transactionId")]
    [InlineData("amount")]
    [InlineData("outcome")]
    public void MissingValue_IsRejected(string parameter)
    {
        var provider = PaymentProvider.PayU;
        var transactionId = ProviderTransactionId.Create("TX-001");
        var amount = new Money(50m, Currency.PLN);
        var outcome = PaymentOutcome.Settled;

        var exception = Assert.Throws<ArgumentNullException>(() => parameter switch
        {
            "provider" => CreateWith(null, transactionId, amount, outcome),
            "transactionId" => CreateWith(provider, null, amount, outcome),
            "amount" => CreateWith(provider, transactionId, null, outcome),
            _ => CreateWith(provider, transactionId, amount, null),
        });

        Assert.Equal(parameter, exception.ParamName);
    }
}
