using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.Core.Payments.Settlements.Messages;

/// <summary>
/// Command for <c>PaymentModule</c>: execute the refund. Amount and status are read from the refund by
/// <see cref="RefundId"/>. Recorded in the outbox in the same transaction as the overpayment and its refund.
/// </summary>
public sealed record ExecuteRefund : OutboxMessage
{
    private ExecuteRefund(Guid messageId, Guid orderId, Guid refundId, DateTime createdDateTimeUtc)
        : base(messageId, orderId, createdDateTimeUtc)
    {
        RefundId = refundId;
    }

    public override string MessageType => "ExecuteRefund";

    public Guid RefundId { get; }

    /// <exception cref="ArgumentException">
    /// The refund does not refund the payment, the message id is empty or the time is not UTC.
    /// </exception>
    public static ExecuteRefund For(RecordedPayment payment, Refund refund, Guid messageId, DateTime createdDateTimeUtc)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(refund);
        if (refund.PaymentId != payment.PaymentId)
        {
            throw new ArgumentException(
                $"Refund {refund.RefundId} refunds payment {refund.PaymentId}, not {payment.PaymentId}.",
                nameof(refund));
        }

        return new ExecuteRefund(messageId, payment.OrderId, refund.RefundId, createdDateTimeUtc);
    }
}
