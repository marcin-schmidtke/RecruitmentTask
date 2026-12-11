using Dapper;
using Npgsql;
using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.IntegrationTests.Infrastructure;

/// <summary>
/// The tests' view of the payment tables. The tables are a contract with other modules: <c>OrderModule</c> owns
/// obligations and attempts, and reads the settlement state and the outbox. So assertions read the stored rows with
/// SQL of their own instead of the production repositories, whose matching mistakes on write and read would cancel
/// out. Every call uses a new connection and sees only committed state. Schema and migration tests query the
/// database directly, because the schema itself is what they check.
/// </summary>
public sealed class SettlementTestRepository(TestDatabaseFixture database)
{
    private static readonly string PaymentColumns = $"""
        payment_id AS PaymentId, payment_attempt_id AS PaymentAttemptId, order_id AS OrderId,
        {StoredCodes.NameOf("provider", StoredCodes.Provider)} AS Provider, transaction_id AS TransactionId,
        amount AS Amount, {StoredCodes.NameOf("currency", StoredCodes.Currency)} AS Currency,
        {StoredCodes.NameOf("outcome", StoredCodes.Outcome)} AS Outcome
        """;

    private static readonly string RefundColumns = $"""
        r.refund_id AS RefundId, r.payment_id AS PaymentId, r.amount AS Amount,
        {StoredCodes.NameOf("r.currency", StoredCodes.Currency)} AS Currency,
        {StoredCodes.NameOf("r.status", StoredCodes.RefundStatus)} AS Status, r.created_datetime_utc AS CreatedDateTimeUtc
        """;

    private const string OutboxColumns = """
        message_id AS MessageId, message_type AS MessageType, order_id AS OrderId, payload::text AS Payload,
        (payload ->> 'paymentId')::uuid AS PaymentId, (payload ->> 'refundId')::uuid AS RefundId,
        created_datetime_utc AS CreatedDateTimeUtc
        """;

    // Obligations and attempts belong to OrderModule; the payment module has no code that writes them.
    public Task AddObligationAsync(Guid orderId, decimal amount, string currency) =>
        ExecuteAsync(
            "INSERT INTO payment.payment_obligations (order_id, amount, currency) VALUES (@OrderId, @Amount, @Currency)",
            new { OrderId = orderId, Amount = amount, Currency = StoredCodes.Currency[currency] });

    public Task AddAttemptAsync(PaymentAttempt attempt) =>
        ExecuteAsync(
            """
            INSERT INTO payment.payment_attempts
                (payment_attempt_id, order_id, provider, amount, currency)
            VALUES (@PaymentAttemptId, @OrderId, @Provider, @Amount, @Currency)
            """,
            new
            {
                attempt.PaymentAttemptId,
                attempt.OrderId,
                Provider = StoredCodes.Provider[attempt.Provider.Name],
                Amount = attempt.Amount.Value,
                Currency = StoredCodes.Currency[attempt.Amount.Currency.Name],
            });

    /// <summary>
    /// Counts of everything the settlement records for the order, read in one statement.
    /// </summary>
    public async Task<OrderRecords> CountOrderRecordsAsync(Guid orderId) =>
        (await QuerySingleOrDefaultAsync<OrderRecords>(
            """
            SELECT
                (SELECT count(*) FROM payment.payments WHERE order_id = @OrderId) AS Payments,
                (SELECT count(*) FROM payment.payments WHERE order_id = @OrderId AND outcome = @Settled)
                    AS SettledPayments,
                (SELECT count(*) FROM payment.outbox_messages
                    WHERE order_id = @OrderId AND message_type = 'PaymentSettled') AS PaymentSettled,
                (SELECT count(*) FROM payment.refunds r JOIN payment.payments p ON p.payment_id = r.payment_id
                    WHERE p.order_id = @OrderId) AS Refunds,
                (SELECT count(*) FROM payment.outbox_messages
                    WHERE order_id = @OrderId AND message_type = 'ExecuteRefund') AS ExecuteRefund
            """,
            new { OrderId = orderId, Settled = StoredCodes.Outcome["Settled"] }))!;

    public Task<IReadOnlyList<PaymentRecord>> PaymentsOfOrderAsync(Guid orderId) =>
        QueryAsync<PaymentRecord>(
            $"SELECT {PaymentColumns} FROM payment.payments WHERE order_id = @OrderId",
            new { OrderId = orderId });

    public Task<IReadOnlyList<PaymentRecord>> PaymentsOfTransactionAsync(string provider, string transactionId) =>
        QueryAsync<PaymentRecord>(
            $"SELECT {PaymentColumns} FROM payment.payments WHERE provider = @Provider AND transaction_id = @TransactionId",
            new { Provider = StoredCodes.Provider[provider], TransactionId = transactionId });

    public Task<IReadOnlyList<RefundRecord>> RefundsOfOrderAsync(Guid orderId) =>
        QueryAsync<RefundRecord>(
            $"""
            SELECT {RefundColumns}
            FROM payment.refunds r JOIN payment.payments p ON p.payment_id = r.payment_id
            WHERE p.order_id = @OrderId
            """,
            new { OrderId = orderId });

    public Task<OutboxMessageRecord?> FindOutboxMessageAsync(Guid messageId) =>
        QuerySingleOrDefaultAsync<OutboxMessageRecord>(
            $"SELECT {OutboxColumns} FROM payment.outbox_messages WHERE message_id = @MessageId",
            new { MessageId = messageId });

    public Task<IReadOnlyList<OutboxMessageRecord>> OutboxMessagesOfOrderAsync(Guid orderId) =>
        QueryAsync<OutboxMessageRecord>(
            $"SELECT {OutboxColumns} FROM payment.outbox_messages WHERE order_id = @OrderId",
            new { OrderId = orderId });

    /// <summary>
    /// Holds the order lock like any other code sharing the database would: a transaction-level advisory lock on the
    /// hash of the lock name. Disposing the result releases it.
    /// </summary>
    public async Task<IAsyncDisposable> HoldOrderLockAsync(Guid orderId)
    {
        var connection = await database.OpenConnectionAsync();
        var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync(
            "SELECT pg_advisory_xact_lock(hashtextextended(@Name, 0))",
            new { Name = $"lock_order_{orderId:D}" },
            transaction);

        return new LockHolder(connection, transaction);
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await database.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private async Task<T?> QuerySingleOrDefaultAsync<T>(string sql, object parameters)
    {
        await using var connection = await database.OpenConnectionAsync();
        return await connection.QuerySingleOrDefaultAsync<T>(sql, parameters);
    }

    private async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object parameters)
    {
        await using var connection = await database.OpenConnectionAsync();
        return (await connection.QueryAsync<T>(sql, parameters)).AsList();
    }

    private sealed class LockHolder(NpgsqlConnection connection, NpgsqlTransaction transaction) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}

/// <summary>What the settlement recorded for one order.</summary>
public sealed record OrderRecords(long Payments, long SettledPayments, long PaymentSettled, long Refunds, long ExecuteRefund)
{
    public static OrderRecords Nothing { get; } = new(0, 0, 0, 0, 0);
}

public sealed record PaymentRecord(
    Guid PaymentId,
    Guid PaymentAttemptId,
    Guid OrderId,
    string Provider,
    string TransactionId,
    decimal Amount,
    string Currency,
    string Outcome);

public sealed record RefundRecord(
    Guid RefundId,
    Guid PaymentId,
    decimal Amount,
    string Currency,
    string Status,
    DateTime CreatedDateTimeUtc);

/// <summary>
/// <see cref="Payload"/> is the stored <c>jsonb</c> as text, for checking its exact fields; the payment and refund ids
/// are read from it.
/// </summary>
public sealed record OutboxMessageRecord(
    Guid MessageId,
    string MessageType,
    Guid OrderId,
    string Payload,
    Guid? PaymentId,
    Guid? RefundId,
    DateTime CreatedDateTimeUtc);
