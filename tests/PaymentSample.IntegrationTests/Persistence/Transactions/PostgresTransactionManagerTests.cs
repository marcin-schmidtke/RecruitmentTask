using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Infrastructure.Payments.Persistence.Repositories;
using PaymentSample.Infrastructure.Payments.Persistence.Transactions;
using PaymentSample.IntegrationTests.Infrastructure;

namespace PaymentSample.IntegrationTests.Persistence.Transactions;

public sealed class PostgresTransactionManagerTests(TestDatabaseFixture database)
{
    private readonly PostgresTransactionManager _transactionManager = new(database.DataSource);
    private readonly PostgresPaymentRepository _payments = new(database.DataSource);

    /// <summary>
    /// READ COMMITTED: a later statement of an open transaction sees a payment committed meanwhile by another
    /// connection. The settlement relies on this to read a concurrently recorded duplicate. Under REPEATABLE READ the
    /// second read would use the snapshot of the first one and find nothing.
    /// </summary>
    [Fact]
    public async Task Transaction_SeesPaymentsCommittedByOthersAfterItsFirstRead()
    {
        var payment = await NewPaymentAsync();
        await using var transaction = await _transactionManager.BeginTransactionAsync(TestContext.Current.CancellationToken);
        Assert.Null(await _payments.FindByTransactionAsync(
            payment.Provider,
            payment.TransactionId,
            transaction,
            TestContext.Current.CancellationToken));

        await database.InTransactionAsync(other =>
            _payments.TryAddAsync(payment, other, TestContext.Current.CancellationToken));

        var recorded = await _payments.FindByTransactionAsync(
            payment.Provider,
            payment.TransactionId,
            transaction,
            TestContext.Current.CancellationToken);
        Assert.Equal(payment.PaymentId, recorded?.PaymentId);
    }

    private async Task<RecordedPayment> NewPaymentAsync()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        return SettlementRows.PaymentFor(await rows.AddAttemptAsync(), PaymentOutcome.Settled);
    }
}
