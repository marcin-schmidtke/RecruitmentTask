using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.Core.Payments.Settlements.Messages;

/// <summary>
/// Event for <c>OrderModule</c>: the payment settled the order's obligation. Recorded in the outbox in the same
/// transaction as the payment.
/// </summary>
public sealed record PaymentSettled : OutboxMessage
{
    private PaymentSettled(Guid messageId, Guid orderId, Guid paymentId, DateTime createdDateTimeUtc)
        : base(messageId, orderId, createdDateTimeUtc)
    {
        PaymentId = paymentId;
    }

    public override string MessageType => "PaymentSettled";

    public Guid PaymentId { get; }

    /// <exception cref="ArgumentException">
    /// The payment is not <see cref="PaymentOutcome.Settled"/>, the message id is empty or the time is not UTC.
    /// </exception>
    public static PaymentSettled For(RecordedPayment payment, Guid messageId, DateTime createdDateTimeUtc)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (payment.Outcome != PaymentOutcome.Settled)
        {
            throw new ArgumentException(
                $"Only a settling payment raises PaymentSettled, but the payment has outcome '{payment.Outcome}'.",
                nameof(payment));
        }

        return new PaymentSettled(messageId, payment.OrderId, payment.PaymentId, createdDateTimeUtc);
    }
}
