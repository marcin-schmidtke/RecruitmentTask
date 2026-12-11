namespace PaymentSample.Core.Payments.Settlements.Results;

/// <summary>
/// The result of settling one payment confirmation. Created only by the factory methods, which set exactly the
/// properties that belong to the status; properties have no setters, so a copy made with <c>with</c> cannot break this.
/// </summary>
public sealed record PaymentSettlementResult
{
    private PaymentSettlementResult(
        PaymentSettlementStatus status,
        Guid? paymentId = null,
        bool replayed = false)
    {
        Status = status;
        PaymentId = paymentId;
        Replayed = replayed;
    }

    public PaymentSettlementStatus Status { get; }

    /// <summary>
    /// Set only for <see cref="PaymentSettlementStatus.Settled"/> and <see cref="PaymentSettlementStatus.Overpayment"/>.
    /// </summary>
    public Guid? PaymentId { get; }

    /// <summary>
    /// <see langword="true"/> when the result is the one recorded earlier for the same confirmation.
    /// </summary>
    public bool Replayed { get; }

    public static PaymentSettlementResult Settled(Guid paymentId, bool replayed) =>
        new(PaymentSettlementStatus.Settled, CommonTypesValidation.NotEmpty(paymentId), replayed);

    public static PaymentSettlementResult Overpayment(Guid paymentId, bool replayed) =>
        new(PaymentSettlementStatus.Overpayment, CommonTypesValidation.NotEmpty(paymentId), replayed);

    public static PaymentSettlementResult Conflict() => new(PaymentSettlementStatus.Conflict);

    public static PaymentSettlementResult AttemptNotFound() => new(PaymentSettlementStatus.AttemptNotFound);

    public static PaymentSettlementResult Mismatch() => new(PaymentSettlementStatus.Mismatch);

    public static PaymentSettlementResult LockTimeout() => new(PaymentSettlementStatus.LockTimeout);
}
