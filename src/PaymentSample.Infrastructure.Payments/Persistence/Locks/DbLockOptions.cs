namespace PaymentSample.Infrastructure.Payments.Persistence.Locks;

/// <summary>
/// Settings of database locks, bound from the <see cref="SectionName"/> section of each environment's configuration.
/// Kept apart from the connection settings. There is no default in code: a missing value stops the application.
/// </summary>
public sealed class DbLockOptions
{
    public const string SectionName = "DbLocks";

    /// <summary>
    /// PostgreSQL accepts <c>lock_timeout</c> up to <see cref="int.MaxValue"/> milliseconds.
    /// </summary>
    public static TimeSpan MaxLockTimeout { get; } = TimeSpan.FromMilliseconds(int.MaxValue);

    public static string InvalidLockTimeoutMessage { get; } =
        $"{SectionName}:{nameof(LockTimeout)} must be greater than zero and at most {MaxLockTimeout}.";

    /// <summary>
    /// How long acquiring a lock may wait. Applies only to the lock itself, not to other statements of the transaction.
    /// </summary>
    public TimeSpan LockTimeout { get; set; }

    public bool IsValid() => LockTimeout > TimeSpan.Zero && LockTimeout <= MaxLockTimeout;
}
