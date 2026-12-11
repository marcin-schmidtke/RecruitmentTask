namespace PaymentSample.Core.Payments.Settlements.Models;

/// <summary>
/// A payment recorded by the settlement, identified by its provider and transaction id.
/// </summary>
public sealed class RecordedPayment
{
    /// <exception cref="ArgumentException">An identifier is empty or the recording time is not UTC.</exception>
    /// <exception cref="ArgumentNullException">The provider, the transaction id, the amount or the outcome is missing.</exception>
    public RecordedPayment(
        Guid paymentId,
        Guid paymentAttemptId,
        Guid orderId,
        PaymentProvider provider,
        ProviderTransactionId transactionId,
        Money amount,
        PaymentOutcome outcome,
        DateTime recordedDateTimeUtc)
    {
        PaymentId = CommonTypesValidation.NotEmpty(paymentId);
        PaymentAttemptId = CommonTypesValidation.NotEmpty(paymentAttemptId);
        OrderId = CommonTypesValidation.NotEmpty(orderId);
        Provider = provider ?? throw new ArgumentNullException(nameof(provider));
        TransactionId = transactionId ?? throw new ArgumentNullException(nameof(transactionId));
        Amount = amount ?? throw new ArgumentNullException(nameof(amount));
        Outcome = outcome ?? throw new ArgumentNullException(nameof(outcome));
        RecordedDateTimeUtc = CommonTypesValidation.Utc(recordedDateTimeUtc);
    }

    public Guid PaymentId { get; }

    public Guid PaymentAttemptId { get; }

    public Guid OrderId { get; }

    public PaymentProvider Provider { get; }

    public ProviderTransactionId TransactionId { get; }

    public Money Amount { get; }

    public PaymentOutcome Outcome { get; }

    public DateTime RecordedDateTimeUtc { get; }
}
