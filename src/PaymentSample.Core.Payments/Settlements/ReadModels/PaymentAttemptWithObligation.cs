using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.Core.Payments.Settlements.ReadModels;

/// <summary>
/// An attempt read together with the obligation of its order, so a confirmation is checked against both in one read.
/// </summary>
public sealed record PaymentAttemptWithObligation
{
    /// <exception cref="ArgumentException">The obligation belongs to another order than the attempt.</exception>
    public PaymentAttemptWithObligation(PaymentAttempt attempt, PaymentObligation obligation)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        ArgumentNullException.ThrowIfNull(obligation);
        if (attempt.OrderId != obligation.OrderId)
        {
            throw new ArgumentException(
                $"Attempt {attempt.PaymentAttemptId} belongs to order {attempt.OrderId}, not {obligation.OrderId}.",
                nameof(obligation));
        }

        Attempt = attempt;
        Obligation = obligation;
    }

    public PaymentAttempt Attempt { get; }

    public PaymentObligation Obligation { get; }
}
