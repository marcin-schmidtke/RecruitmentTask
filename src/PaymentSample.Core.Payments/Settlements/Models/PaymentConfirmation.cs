namespace PaymentSample.Core.Payments.Settlements.Models;

/// <summary>
/// A payment confirmed by a provider, e.g. in a signed webhook notification or the answer to a status query: the input
/// of the settlement. The provider names its transaction; the attempt is the one whose id the shop sent when the
/// payment was created.
/// </summary>
public sealed class PaymentConfirmation
{
    /// <exception cref="ArgumentException"><paramref name="paymentAttemptId"/> is empty.</exception>
    /// <exception cref="ArgumentNullException">The provider, the transaction id or the amount is missing.</exception>
    public PaymentConfirmation(
        Guid paymentAttemptId,
        PaymentProvider provider,
        ProviderTransactionId transactionId,
        Money amount)
    {
        PaymentAttemptId = CommonTypesValidation.NotEmpty(paymentAttemptId);
        Provider = provider ?? throw new ArgumentNullException(nameof(provider));
        TransactionId = transactionId ?? throw new ArgumentNullException(nameof(transactionId));
        Amount = amount ?? throw new ArgumentNullException(nameof(amount));
    }

    public Guid PaymentAttemptId { get; }

    public PaymentProvider Provider { get; }

    public ProviderTransactionId TransactionId { get; }

    public Money Amount { get; }
}
