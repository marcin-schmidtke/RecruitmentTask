namespace PaymentSample.Core.Payments.Settlements.Models;

/// <summary>
/// A refund is created only from the payment it refunds, so its amount always matches that payment.
/// Properties have no setters: a copy made with <c>with</c> cannot break this link.
/// </summary>
public sealed record Refund
{
    private Refund(Guid refundId, RecordedPayment payment, DateTime createdDateTimeUtc)
    {
        RefundId = CommonTypesValidation.NotEmpty(refundId);
        PaymentId = payment.PaymentId;
        Amount = payment.Amount;
        Status = RefundStatus.Pending;
        CreatedDateTimeUtc = CommonTypesValidation.Utc(createdDateTimeUtc);
    }

    public Guid RefundId { get; }

    public Guid PaymentId { get; }

    public Money Amount { get; }

    public RefundStatus Status { get; }

    public DateTime CreatedDateTimeUtc { get; }

    /// <summary>
    /// Creates a pending refund of the full amount of the payment.
    /// </summary>
    /// <exception cref="ArgumentException">The payment is not an overpayment.</exception>
    public static Refund ForOverpayment(RecordedPayment payment, Guid refundId, DateTime createdDateTimeUtc)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (payment.Outcome != PaymentOutcome.Overpayment)
        {
            throw new ArgumentException(
                $"Only an overpayment can be refunded, but the payment has outcome '{payment.Outcome}'.",
                nameof(payment));
        }

        return new Refund(refundId, payment, createdDateTimeUtc);
    }
}
