using System.Globalization;
using Dapper;
using Microsoft.Extensions.Options;
using Npgsql;
using PaymentSample.Core.Payments.Locks;
using PaymentSample.Core.Payments.Transactions;
using PaymentSample.Infrastructure.Payments.Persistence.Transactions;

namespace PaymentSample.Infrastructure.Payments.Persistence.Locks;

/// <summary>
/// A transaction-level PostgreSQL advisory lock keyed by the hash of the lock name. The configured wait limit is set
/// with <c>lock_timeout</c> only for the lock statement and the previous value is restored afterwards, so later
/// statements of the transaction, e.g. an insert waiting for a concurrent insert of the same key, keep their own limit.
/// </summary>
public sealed class PostgresDbLockProvider : IDbLockProvider
{
    // Four statements sent in one round trip. The previous lock_timeout is kept in a custom setting, so it is restored
    // without a separate read. set_config with is_local = true works like SET LOCAL: both values end with the
    // transaction. When the lock times out, the transaction is aborted and the last statement does not run.
    private const string AcquireSql = """
        SELECT set_config('payment_sample.previous_lock_timeout', current_setting('lock_timeout'), true);
        SELECT set_config('lock_timeout', @LockTimeout, true);
        SELECT pg_advisory_xact_lock(hashtextextended(@LockName, 0));
        SELECT set_config('lock_timeout', current_setting('payment_sample.previous_lock_timeout'), true);
        """;

    private readonly string _lockTimeout;

    /// <param name="options">Validated when the application starts, see <see cref="DbLockOptions.IsValid"/>.</param>
    public PostgresDbLockProvider(IOptions<DbLockOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        // Rounded up, so a sub-millisecond remainder never shortens the wait.
        var milliseconds = (long)Math.Ceiling(options.Value.LockTimeout.TotalMilliseconds);
        _lockTimeout = milliseconds.ToString(CultureInfo.InvariantCulture) + "ms";
    }

    public async Task<DbLockResult> AcquireAsync(
        LockId lockId,
        ITransaction transaction,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lockId);
        await using var scope = PostgresConnectionScope.InTransaction(transaction);

        try
        {
            await scope.Connection.ExecuteAsync(
                scope.Command(AcquireSql, new { LockTimeout = _lockTimeout, LockName = lockId.Name }, cancellationToken));
            return DbLockResult.Acquired;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            // The failed statement aborts the transaction; the caller disposes it, which rolls it back.
            return DbLockResult.Timeout;
        }
    }
}
