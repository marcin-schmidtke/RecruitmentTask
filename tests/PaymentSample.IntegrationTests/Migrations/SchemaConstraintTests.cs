using Npgsql;
using PaymentSample.IntegrationTests.Infrastructure;

namespace PaymentSample.IntegrationTests.Migrations;

/// <summary>
/// Direct SQL writes against the migrated schema. Every test uses its own identifiers and
/// filters its assertions by them, so tests share the database without interfering.
/// Dictionary columns hold codes: currency 985 = PLN; provider 1 = PayU, 2 = Przelewy24; outcome 1 = Settled;
/// refund status 1 = Pending.
/// </summary>
public sealed class SchemaConstraintTests(TestDatabaseFixture database)
{
    private static readonly string[] AmountTables = ["payment_obligations", "payment_attempts", "payments", "refunds"];

    public static TheoryData<string, string> RejectedAmounts => Combine(
        "50.001",
        "50.000000000000000000000000000001",
        "0",
        "-50.00",
        "10000000000000000.00");

    public static TheoryData<string, string> AcceptedAmounts => Combine(
        "50.000", "50", "0.01", "9999999999999999.99");

    [Theory]
    [MemberData(nameof(RejectedAmounts))]
    public async Task DirectInsert_RejectsNonPositiveTooLargeOrTooPreciseAmount(string table, string amount)
    {
        var rows = new AmountRows();

        var exception = await Assert.ThrowsAsync<PostgresException>(() => InsertAmountAsync(rows, table, amount));

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        Assert.Equal("ck_amount_positive_value", exception.ConstraintName);
        Assert.Equal(
            0L,
            await database.ScalarAsync<long>(
                "SELECT count(*) FROM payment.payment_obligations WHERE order_id = @orderId",
                ("orderId", rows.OrderId)));
    }

    [Theory]
    [MemberData(nameof(AcceptedAmounts))]
    public async Task DirectInsert_AcceptsAmountUpToTheSecondDecimalPlace(string table, string amount)
    {
        var rows = new AmountRows();

        await InsertAmountAsync(rows, table, amount);

        var (keyColumn, keyValue) = rows.KeyOf(table);
        Assert.Equal(
            1L,
            await database.ScalarAsync<long>(
                $"SELECT count(*) FROM payment.{table} WHERE {keyColumn} = @key AND amount = CAST(@amount AS numeric)",
                ("key", keyValue),
                ("amount", amount)));
    }

    // One attempt is one provider transaction: another transaction of the same attempt is rejected, whatever its outcome.
    [Fact]
    public async Task SecondPaymentOfTheSameAttempt_IsRejected()
    {
        var rows = new AmountRows();
        await InsertAmountAsync(rows, "payments", "50.00");

        var exception = await Assert.ThrowsAsync<PostgresException>(() => database.ExecuteAsync(
            """
            INSERT INTO payment.payments
                (payment_id, payment_attempt_id, order_id, provider, transaction_id, amount, currency, outcome,
                 recorded_datetime_utc)
            VALUES (gen_random_uuid(), @attemptId, @orderId, 1, @transactionId, 50.00, 985, 2, now());
            """,
            ("attemptId", rows.AttemptId),
            ("orderId", rows.OrderId),
            ("transactionId", $"TX-{Guid.NewGuid():N}")));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
        Assert.Equal("uq_payments_payment_attempt_id", exception.ConstraintName);
    }

    // A second attempt of the order, so that only the settled-order index can reject the payment.
    [Fact]
    public async Task SecondSettledPaymentForTheSameOrder_IsRejected()
    {
        var rows = new AmountRows();
        await InsertAmountAsync(rows, "payments", "50.00");

        var exception = await Assert.ThrowsAsync<PostgresException>(() => database.ExecuteAsync(
            """
            INSERT INTO payment.payment_attempts (payment_attempt_id, order_id, provider, amount, currency)
            VALUES (@secondAttemptId, @orderId, 1, 50.00, 985);
            INSERT INTO payment.payments
                (payment_id, payment_attempt_id, order_id, provider, transaction_id, amount, currency, outcome,
                 recorded_datetime_utc)
            VALUES (gen_random_uuid(), @secondAttemptId, @orderId, 1, @transactionId, 50.00, 985, 1, now());
            """,
            ("secondAttemptId", Guid.NewGuid()),
            ("orderId", rows.OrderId),
            ("transactionId", $"TX-{Guid.NewGuid():N}")));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
        Assert.Equal("uq_payments_settled_order_id", exception.ConstraintName);
    }

    /// <summary>
    /// Each dictionary column accepts only the codes of the values the application supports, so data the application
    /// could not read cannot be stored.
    /// </summary>
    [Theory]
    [InlineData("payment_obligations", "currency", "978", "ck_currency_supported")]
    [InlineData("payment_attempts", "provider", "3", "ck_payment_provider_supported")]
    [InlineData("payments", "outcome", "0", "ck_payment_outcome_supported")]
    [InlineData("refunds", "status", "2", "ck_refund_status_supported")]
    public async Task DirectInsert_RejectsAnUnknownDictionaryCode(
        string table,
        string column,
        string unknownCode,
        string expectedConstraint)
    {
        var rows = new AmountRows();
        await InsertAmountAsync(rows, table, "50.00");
        var (keyColumn, keyValue) = rows.KeyOf(table);

        var exception = await Assert.ThrowsAsync<PostgresException>(() => database.ExecuteAsync(
            $"UPDATE payment.{table} SET {column} = {unknownCode} WHERE {keyColumn} = @key",
            ("key", keyValue)));

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        Assert.Equal(expectedConstraint, exception.ConstraintName);
    }

    private static TheoryData<string, string> Combine(params string[] amounts)
    {
        var data = new TheoryData<string, string>();
        foreach (var table in AmountTables)
        {
            foreach (var amount in amounts)
            {
                data.Add(table, amount);
            }
        }

        return data;
    }

    /// <summary>
    /// Inserts one row with the tested amount into the table, after inserting valid parent rows, in a single
    /// statement batch (one implicit transaction). The amount is sent as text and cast in SQL, so values beyond
    /// .NET decimal precision reach the database unchanged.
    /// </summary>
    private Task InsertAmountAsync(AmountRows rows, string table, string amount)
    {
        string[] chain =
        [
            """
            INSERT INTO payment.payment_obligations (order_id, amount, currency)
            VALUES (@orderId, {0}, 985);
            """,
            """
            INSERT INTO payment.payment_attempts
                (payment_attempt_id, order_id, provider, amount, currency)
            VALUES (@attemptId, @orderId, 1, {0}, 985);
            """,
            """
            INSERT INTO payment.payments
                (payment_id, payment_attempt_id, order_id, provider, transaction_id, amount, currency, outcome,
                 recorded_datetime_utc)
            VALUES (@paymentId, @attemptId, @orderId, 1, @transactionId, {0}, 985, 1, now());
            """,
            """
            INSERT INTO payment.refunds (refund_id, payment_id, amount, currency, status, created_datetime_utc)
            VALUES (@refundId, @paymentId, {0}, 985, 1, now());
            """,
        ];

        var targetIndex = Array.IndexOf(AmountTables, table);
        var sql = string.Concat(chain
            .Take(targetIndex + 1)
            .Select((statement, index) =>
                string.Format(statement, index == targetIndex ? "CAST(@amount AS numeric)" : "50.00")));

        return database.ExecuteAsync(
            sql,
            ("orderId", rows.OrderId),
            ("attemptId", rows.AttemptId),
            ("paymentId", rows.PaymentId),
            ("refundId", rows.RefundId),
            ("transactionId", rows.TransactionId),
            ("amount", amount));
    }

    private sealed record AmountRows
    {
        public Guid OrderId { get; } = Guid.NewGuid();
        public Guid AttemptId { get; } = Guid.NewGuid();
        public Guid PaymentId { get; } = Guid.NewGuid();
        public Guid RefundId { get; } = Guid.NewGuid();
        public string TransactionId { get; } = $"TX-{Guid.NewGuid():N}";

        public (string Column, Guid Value) KeyOf(string table) => table switch
        {
            "payment_obligations" => ("order_id", OrderId),
            "payment_attempts" => ("payment_attempt_id", AttemptId),
            "payments" => ("payment_id", PaymentId),
            "refunds" => ("refund_id", RefundId),
            _ => throw new ArgumentOutOfRangeException(nameof(table), table, null),
        };
    }
}
