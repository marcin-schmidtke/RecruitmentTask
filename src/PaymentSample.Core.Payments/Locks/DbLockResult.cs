namespace PaymentSample.Core.Payments.Locks;

public enum DbLockResult
{
    Acquired,

    /// <summary>
    /// The lock was not acquired within the configured wait limit. The open transaction can no longer be used and must
    /// be disposed.
    /// </summary>
    Timeout,
}
