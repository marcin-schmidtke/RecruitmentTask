using Dapper;
using Npgsql;
using PaymentSample.Core.Payments.Transactions;

namespace PaymentSample.Infrastructure.Payments.Persistence.Transactions;

/// <summary>
/// The connection a repository call runs on, and the one place that builds its commands. A reading call passes
/// <c>ITransaction?</c> to <see cref="OpenAsync"/>: without a transaction it gets its own connection, released when the
/// scope is disposed. A writing call and a lock require the transaction and use <see cref="InTransaction"/>.
/// </summary>
internal sealed class PostgresConnectionScope : IAsyncDisposable
{
    private readonly bool _ownsConnection;

    private PostgresConnectionScope(NpgsqlConnection connection, NpgsqlTransaction? transaction, bool ownsConnection)
    {
        Connection = connection;
        Transaction = transaction;
        _ownsConnection = ownsConnection;
    }

    public NpgsqlConnection Connection { get; }

    public NpgsqlTransaction? Transaction { get; }

    /// <summary>
    /// The connection of the transaction or, without one, a new connection from the data source.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The transaction was not opened by <see cref="PostgresTransactionManager"/>.
    /// </exception>
    public static async Task<PostgresConnectionScope> OpenAsync(
        NpgsqlDataSource dataSource,
        ITransaction? transaction,
        CancellationToken cancellationToken)
    {
        if (transaction is not null)
        {
            return InTransaction(transaction);
        }

        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return new PostgresConnectionScope(connection, transaction: null, ownsConnection: true);
    }

    /// <summary>
    /// The connection of the transaction. The transaction owns it, so disposing the scope leaves it open.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The transaction was not opened by <see cref="PostgresTransactionManager"/>.
    /// </exception>
    public static PostgresConnectionScope InTransaction(ITransaction transaction)
    {
        var postgresTransaction = PostgresTransaction.From(transaction, nameof(transaction));
        return new PostgresConnectionScope(
            postgresTransaction.Connection,
            postgresTransaction.Transaction,
            ownsConnection: false);
    }

    /// <summary>
    /// A Dapper command in this scope's transaction. Values are always passed as parameters, never put into the SQL.
    /// </summary>
    public CommandDefinition Command(string sql, object parameters, CancellationToken cancellationToken) =>
        new(sql, parameters, Transaction, cancellationToken: cancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (_ownsConnection)
        {
            await Connection.DisposeAsync();
        }
    }
}
