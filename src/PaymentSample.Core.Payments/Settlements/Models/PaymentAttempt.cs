namespace PaymentSample.Core.Payments.Settlements.Models;

/// <summary>
/// A payment the shop started with a provider for an order. It is recorded before the provider is called, and its
/// <see cref="PaymentAttemptId"/> is the reference the provider gets, e.g. PayU's <c>extOrderId</c>. Read only: the
/// settlement never changes an attempt.
/// </summary>
public sealed class PaymentAttempt
{
    /// <exception cref="ArgumentException">An identifier is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="provider"/> or <paramref name="amount"/> is missing.</exception>
    public PaymentAttempt(
        Guid paymentAttemptId,
        Guid orderId,
        PaymentProvider provider,
        Money amount)
    {
        PaymentAttemptId = CommonTypesValidation.NotEmpty(paymentAttemptId);
        OrderId = CommonTypesValidation.NotEmpty(orderId);
        Provider = provider ?? throw new ArgumentNullException(nameof(provider));
        Amount = amount ?? throw new ArgumentNullException(nameof(amount));
    }

    public Guid PaymentAttemptId { get; }

    public Guid OrderId { get; }

    public PaymentProvider Provider { get; }

    public Money Amount { get; }

    /// <summary>
    /// Whether a payment with these data belongs to this attempt. The amount is compared by value, so trailing zeros
    /// do not matter, and it is never rounded.
    /// </summary>
    public bool Matches(PaymentProvider provider, Money amount)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(amount);

        return Provider == provider && Amount == amount;
    }
}
