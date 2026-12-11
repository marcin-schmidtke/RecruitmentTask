using Npgsql;
using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Core.Payments.Settlements.Persistence;
using PaymentSample.Infrastructure.Payments.Persistence.Repositories;
using PaymentSample.IntegrationTests.Infrastructure;

namespace PaymentSample.IntegrationTests.Persistence.Repositories;

public sealed class PostgresPaymentRepositoryTests(TestDatabaseFixture database)
{
    private readonly PostgresPaymentRepository _payments = new(database.DataSource);
    private readonly SettlementTestRepository _records = new(database);

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private Task<PaymentRecordResult> TryAddAsync(RecordedPayment payment) =>
        database.InTransactionAsync(transaction => _payments.TryAddAsync(payment, transaction, CancellationToken));

    [Fact]
    public async Task TryAdd_NewPayment_IsRecordedAndReadBackByItsTransaction()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync(PaymentProvider.Przelewy24);
        var payment = SettlementRows.PaymentFor(attempt, PaymentOutcome.Settled);

        Assert.Equal(PaymentRecordResult.Recorded, await TryAddAsync(payment));

        var recorded = await _payments.FindByTransactionAsync(
            payment.Provider,
            payment.TransactionId,
            transaction: null,
            CancellationToken);
        Assert.NotNull(recorded);
        Assert.Equivalent(payment, recorded, strict: true);
        Assert.Equal(DateTimeKind.Utc, recorded.RecordedDateTimeUtc.Kind);
    }

    // The same transaction for an attempt of another order: the race the order lock does not cover.
    [Fact]
    public async Task TryAdd_SameTransaction_IsAlreadyRecordedAndKeepsTheFirstPayment()
    {
        var firstOrder = await new SettlementRows(database).WithObligationAsync();
        var secondOrder = await new SettlementRows(database).WithObligationAsync();
        var first = SettlementRows.PaymentFor(await firstOrder.AddAttemptAsync(), PaymentOutcome.Settled);
        var second = SettlementRows.PaymentFor(
            await secondOrder.AddAttemptAsync(),
            PaymentOutcome.Settled,
            first.TransactionId.Value);
        await TryAddAsync(first);

        Assert.Equal(PaymentRecordResult.AlreadyRecorded, await TryAddAsync(second));

        var recorded = await _payments.FindByTransactionAsync(first.Provider, first.TransactionId, null, CancellationToken);
        Assert.Equal(first.PaymentId, recorded!.PaymentId);
        Assert.Empty(await _records.PaymentsOfOrderAsync(secondOrder.OrderId));
    }

    // Only the transaction key is a duplicate; any other unique key fails the insert instead of being skipped.
    [Fact]
    public async Task TryAdd_AnotherTransactionOfAPaidAttempt_IsNotSwallowedAsDuplicate()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();
        await TryAddAsync(SettlementRows.PaymentFor(attempt, PaymentOutcome.Settled));

        var exception = await Assert.ThrowsAsync<PostgresException>(
            () => TryAddAsync(SettlementRows.PaymentFor(attempt, PaymentOutcome.Overpayment)));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
        Assert.Equal("uq_payments_payment_attempt_id", exception.ConstraintName);
    }

    [Fact]
    public async Task TryAdd_SecondSettledPaymentOfTheOrder_IsNotSwallowedAsDuplicate()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        await TryAddAsync(SettlementRows.PaymentFor(await rows.AddAttemptAsync(), PaymentOutcome.Settled));

        var secondSettled = SettlementRows.PaymentFor(await rows.AddAttemptAsync(), PaymentOutcome.Settled);

        var exception = await Assert.ThrowsAsync<PostgresException>(() => TryAddAsync(secondSettled));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
        Assert.Equal("uq_payments_settled_order_id", exception.ConstraintName);
    }

    [Fact]
    public async Task ListByOrder_ReadsEveryPaymentOfTheOrderAndNoOther()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var otherOrder = await new SettlementRows(database).WithObligationAsync();
        var settling = SettlementRows.PaymentFor(await rows.AddAttemptAsync(), PaymentOutcome.Settled);
        var overpayment = SettlementRows.PaymentFor(await rows.AddAttemptAsync(), PaymentOutcome.Overpayment);
        await TryAddAsync(settling);
        await TryAddAsync(overpayment);
        await TryAddAsync(SettlementRows.PaymentFor(await otherOrder.AddAttemptAsync(), PaymentOutcome.Settled));

        var paymentsOfOrder = await _payments.ListByOrderAsync(rows.OrderId, transaction: null, CancellationToken);

        Assert.Equivalent(new[] { settling, overpayment }, paymentsOfOrder, strict: true);
    }

    [Fact]
    public async Task ListByOrder_OrderWithoutPayments_IsEmpty()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        await rows.AddAttemptAsync();

        Assert.Empty(await _payments.ListByOrderAsync(rows.OrderId, transaction: null, CancellationToken));
    }
}
