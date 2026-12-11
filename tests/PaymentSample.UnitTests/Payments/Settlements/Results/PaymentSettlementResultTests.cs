using PaymentSample.Core.Payments.Settlements.Results;

namespace PaymentSample.UnitTests.Payments.Settlements.Results;

public sealed class PaymentSettlementResultTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RecordedResults_CarryPaymentIdAndReplayedFlag(bool replayed)
    {
        var paymentId = Guid.NewGuid();

        var settled = PaymentSettlementResult.Settled(paymentId, replayed);
        var overpayment = PaymentSettlementResult.Overpayment(paymentId, replayed);

        Assert.Equal(PaymentSettlementStatus.Settled, settled.Status);
        Assert.Equal(PaymentSettlementStatus.Overpayment, overpayment.Status);
        Assert.Equal(paymentId, settled.PaymentId);
        Assert.Equal(paymentId, overpayment.PaymentId);
        Assert.Equal(replayed, settled.Replayed);
        Assert.Equal(replayed, overpayment.Replayed);
    }

    [Fact]
    public void RecordedResults_RejectEmptyPaymentId()
    {
        Assert.Throws<ArgumentException>(() => PaymentSettlementResult.Settled(Guid.Empty, replayed: false));
        Assert.Throws<ArgumentException>(() => PaymentSettlementResult.Overpayment(Guid.Empty, replayed: false));
    }

    public static TheoryData<PaymentSettlementResult, PaymentSettlementStatus> ResultsWithoutPayment =>
        new()
        {
            { PaymentSettlementResult.Conflict(), PaymentSettlementStatus.Conflict },
            { PaymentSettlementResult.AttemptNotFound(), PaymentSettlementStatus.AttemptNotFound },
            { PaymentSettlementResult.Mismatch(), PaymentSettlementStatus.Mismatch },
            { PaymentSettlementResult.LockTimeout(), PaymentSettlementStatus.LockTimeout },
        };

    [Theory]
    [MemberData(nameof(ResultsWithoutPayment))]
    public void ResultsWithoutPayment_HaveNoPaymentId(PaymentSettlementResult result, PaymentSettlementStatus status)
    {
        Assert.Equal(status, result.Status);
        Assert.Null(result.PaymentId);
        Assert.False(result.Replayed);
    }
}
