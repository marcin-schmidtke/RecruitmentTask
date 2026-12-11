namespace PaymentSample.Core.Payments.Settlements.Models;

/// <summary>
/// The amount an order must pay. Whether it is settled is not stored here: an obligation is settled when a payment
/// with outcome <see cref="PaymentOutcome.Settled"/> exists for its order.
/// </summary>
public sealed class PaymentObligation
{
    /// <exception cref="ArgumentException"><paramref name="orderId"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="amount"/> is missing.</exception>
    public PaymentObligation(Guid orderId, Money amount)
    {
        OrderId = CommonTypesValidation.NotEmpty(orderId);
        Amount = amount ?? throw new ArgumentNullException(nameof(amount));
    }

    public Guid OrderId { get; }

    public Money Amount { get; }

    /// <summary>
    /// Whether a payment of this amount pays this obligation in full. The amount is compared by value, so trailing
    /// zeros do not matter, and it is never rounded.
    /// </summary>
    public bool Matches(Money amount)
    {
        ArgumentNullException.ThrowIfNull(amount);

        return Amount == amount;
    }
}
