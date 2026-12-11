using Dapper;
using Npgsql;
using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Core.Payments.Settlements.Persistence;
using PaymentSample.Core.Payments.Transactions;
using PaymentSample.Infrastructure.Payments.Persistence.Transactions;

namespace PaymentSample.Infrastructure.Payments.Persistence.Repositories;

public sealed class PostgresPaymentRepository(NpgsqlDataSource dataSource) : IPaymentRepository
{
    private const string PaymentColumns = """
        SELECT payment_id AS PaymentId, payment_attempt_id AS PaymentAttemptId, order_id AS OrderId,
               provider AS Provider, transaction_id AS TransactionId, amount AS Amount, currency AS Currency,
               outcome AS Outcome, recorded_datetime_utc AS RecordedDateTimeUtc
        FROM payment.payments
        """;

    private const string FindByTransactionSql =
        PaymentColumns + "\nWHERE provider = @Provider AND transaction_id = @TransactionId";

    private const string ListByOrderSql = PaymentColumns + "\nWHERE order_id = @OrderId";

    // The conflict target names only the provider and transaction key: a violation of any other unique key, e.g.
    // a second settling payment of one order or a second payment of one attempt, still fails the statement instead of
    // being skipped.
    private const string TryAddSql = """
        INSERT INTO payment.payments
            (payment_id, payment_attempt_id, order_id, provider, transaction_id, amount, currency, outcome,
             recorded_datetime_utc)
        VALUES
            (@PaymentId, @PaymentAttemptId, @OrderId, @Provider, @TransactionId, @Amount, @Currency, @Outcome,
             @RecordedDateTimeUtc)
        ON CONFLICT (provider, transaction_id) DO NOTHING
        """;

    public async Task<RecordedPayment?> FindByTransactionAsync(
        PaymentProvider provider,
        ProviderTransactionId transactionId,
        ITransaction? transaction,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(transactionId);

        await using var scope = await PostgresConnectionScope.OpenAsync(dataSource, transaction, cancellationToken);
        var row = await scope.Connection.QuerySingleOrDefaultAsync<PaymentRow>(
            scope.Command(
                FindByTransactionSql,
                new { Provider = provider.Code, TransactionId = transactionId.Value },
                cancellationToken));

        return row?.ToDomain();
    }

    public async Task<IReadOnlyList<RecordedPayment>> ListByOrderAsync(
        Guid orderId,
        ITransaction? transaction,
        CancellationToken cancellationToken)
    {
        await using var scope = await PostgresConnectionScope.OpenAsync(dataSource, transaction, cancellationToken);
        var rows = await scope.Connection.QueryAsync<PaymentRow>(
            scope.Command(ListByOrderSql, new { OrderId = orderId }, cancellationToken));

        return rows.Select(row => row.ToDomain()).ToList();
    }

    public async Task<PaymentRecordResult> TryAddAsync(
        RecordedPayment payment,
        ITransaction transaction,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payment);
        await using var scope = PostgresConnectionScope.InTransaction(transaction);

        var insertedRows = await scope.Connection.ExecuteAsync(
            scope.Command(TryAddSql, PaymentRow.From(payment), cancellationToken));

        return insertedRows == 1 ? PaymentRecordResult.Recorded : PaymentRecordResult.AlreadyRecorded;
    }

    private sealed record PaymentRow(
        Guid PaymentId,
        Guid PaymentAttemptId,
        Guid OrderId,
        short Provider,
        string TransactionId,
        decimal Amount,
        short Currency,
        short Outcome,
        DateTime RecordedDateTimeUtc)
    {
        public static PaymentRow From(RecordedPayment payment) =>
            new(
                payment.PaymentId,
                payment.PaymentAttemptId,
                payment.OrderId,
                payment.Provider.Code,
                payment.TransactionId.Value,
                payment.Amount.Value,
                payment.Amount.Currency.Code,
                payment.Outcome.Code,
                payment.RecordedDateTimeUtc);

        public RecordedPayment ToDomain() =>
            new(
                PaymentId,
                PaymentAttemptId,
                OrderId,
                PaymentProvider.FromCode(Provider),
                ProviderTransactionId.Create(TransactionId),
                new Money(Amount, Core.Payments.Currency.FromCode(Currency)),
                PaymentOutcome.FromCode(Outcome),
                RecordedDateTimeUtc);
    }
}
