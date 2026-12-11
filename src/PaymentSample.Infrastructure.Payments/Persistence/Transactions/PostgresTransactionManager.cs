using System.Data;
using Npgsql;
using PaymentSample.Core.Payments.Transactions;

namespace PaymentSample.Infrastructure.Payments.Persistence.Transactions;

public sealed class PostgresTransactionManager(NpgsqlDataSource dataSource) : ITransactionManager
{
    public async Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken)
    {
        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            return new PostgresTransaction(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
