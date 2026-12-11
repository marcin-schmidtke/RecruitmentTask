using Npgsql;
using PaymentSample.Core.Payments.Transactions;

namespace PaymentSample.Infrastructure.Payments.Persistence.Transactions;

/// <summary>
/// One connection with its open transaction. Owns both: disposing rolls back an uncommitted transaction and returns
/// the connection to the pool, which also releases the transaction-level advisory locks taken in it.
/// </summary>
internal sealed class PostgresTransaction(NpgsqlConnection connection, NpgsqlTransaction transaction) : ITransaction
{
    public NpgsqlConnection Connection { get; } = connection;

    public NpgsqlTransaction Transaction { get; } = transaction;

    public Task CommitAsync() => Transaction.CommitAsync(CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        try
        {
            await Transaction.DisposeAsync();
        }
        finally
        {
            // Also after a failed rollback, e.g. on a broken connection, the connection goes back to the pool.
            await Connection.DisposeAsync();
        }
    }

    /// <exception cref="ArgumentException">
    /// The transaction was not opened by <see cref="PostgresTransactionManager"/>.
    /// </exception>
    public static PostgresTransaction From(ITransaction transaction, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(transaction, parameterName);

        return transaction as PostgresTransaction
            ?? throw new ArgumentException(
                $"Transaction of type {transaction.GetType().Name} was not opened by {nameof(PostgresTransactionManager)}.",
                parameterName);
    }
}
