namespace PaymentSample.Core.Payments.Settlements.Results;

public enum PaymentSettlementStatus
{
    /// <summary>The payment settled the obligation.</summary>
    Settled,

    /// <summary>The obligation was already settled: the payment was recorded with a pending refund.</summary>
    Overpayment,

    /// <summary>
    /// The provider and transaction id are recorded with another attempt, amount or currency, or the attempt is already
    /// paid by another transaction.
    /// </summary>
    Conflict,

    /// <summary>No attempt has the given reference.</summary>
    AttemptNotFound,

    /// <summary>The provider, amount or currency does not match the attempt or the obligation.</summary>
    Mismatch,

    /// <summary>The order lock was not acquired within the wait limit. Transient.</summary>
    LockTimeout,
}
