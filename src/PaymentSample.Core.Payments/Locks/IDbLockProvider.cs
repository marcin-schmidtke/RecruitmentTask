using PaymentSample.Core.Payments.Transactions;

namespace PaymentSample.Core.Payments.Locks;

/// <summary>
/// A database lock identified by name and not tied to any table, so any code that shares the database can take it.
/// </summary>
public interface IDbLockProvider
{
    /// <summary>
    /// Takes the lock within the transaction and holds it until the transaction is committed or rolled back.
    /// Waits at most the configured limit.
    /// </summary>
    Task<DbLockResult> AcquireAsync(LockId lockId, ITransaction transaction, CancellationToken cancellationToken);
}
