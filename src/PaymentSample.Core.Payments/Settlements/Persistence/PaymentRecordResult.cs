namespace PaymentSample.Core.Payments.Settlements.Persistence;

public enum PaymentRecordResult
{
    Recorded,

    /// <summary>The provider and transaction id are already recorded, e.g. by a concurrent request.</summary>
    AlreadyRecorded,
}
