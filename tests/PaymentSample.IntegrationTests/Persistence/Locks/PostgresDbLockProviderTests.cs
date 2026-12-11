using System.Diagnostics;
using Microsoft.Extensions.Options;
using Npgsql;
using PaymentSample.Core.Payments.Locks;
using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Core.Payments.Settlements.Persistence;
using PaymentSample.Core.Payments.Transactions;
using PaymentSample.Infrastructure.Payments.Persistence.Locks;
using PaymentSample.Infrastructure.Payments.Persistence.Repositories;
using PaymentSample.Infrastructure.Payments.Persistence.Transactions;
using PaymentSample.IntegrationTests.Infrastructure;

namespace PaymentSample.IntegrationTests.Persistence.Locks;

public sealed class PostgresDbLockProviderTests(TestDatabaseFixture database)
{
    private static readonly TimeSpan LockTimeout = TimeSpan.FromMilliseconds(200);

    private readonly PostgresTransactionManager _transactionManager = new(database.DataSource);
    private readonly PostgresDbLockProvider _lockProvider = new(
        Options.Create(new DbLockOptions { LockTimeout = LockTimeout }));

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Acquire_LockHeldByAnotherTransaction_TimesOutAfterTheLimit()
    {
        var lockId = OrderLockId.Create(Guid.NewGuid());
        await using var holder = await BeginAsync();
        await AcquireAsync(lockId, holder);
        await using var waiter = await BeginAsync();

        var stopwatch = Stopwatch.StartNew();
        var result = await AcquireAsync(lockId, waiter);
        stopwatch.Stop();

        Assert.Equal(DbLockResult.Timeout, result);
        Assert.InRange(stopwatch.Elapsed, LockTimeout - TimeSpan.FromMilliseconds(20), TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Lock_IsReleasedWhenTheTransactionEnds(bool commit)
    {
        var lockId = OrderLockId.Create(Guid.NewGuid());
        await using (var holder = await BeginAsync())
        {
            await AcquireAsync(lockId, holder);
            if (commit)
            {
                await holder.CommitAsync();
            }
        }

        await using var next = await BeginAsync();
        Assert.Equal(DbLockResult.Acquired, await AcquireAsync(lockId, next));
    }

    [Fact]
    public async Task TimedOutTransaction_CanBeDisposedAndHoldsNoLock()
    {
        var heldLockId = OrderLockId.Create(Guid.NewGuid());
        var otherLockId = OrderLockId.Create(Guid.NewGuid());
        await using var holder = await BeginAsync();
        await AcquireAsync(heldLockId, holder);

        await using (var waiter = await BeginAsync())
        {
            await AcquireAsync(otherLockId, waiter);
            Assert.Equal(DbLockResult.Timeout, await AcquireAsync(heldLockId, waiter));
        }

        await using var next = await BeginAsync();
        Assert.Equal(DbLockResult.Acquired, await AcquireAsync(otherLockId, next));
    }

    /// <summary>
    /// The limit applies to the lock only and is not left in the transaction: an insert that waits for a concurrent insert of the same provider and
    /// transaction id, for another order, keeps waiting past it and then sees the duplicate.
    /// </summary>
    [Fact]
    public async Task LockLimit_DoesNotApplyToAnInsertWaitingForAConcurrentInsert()
    {
        var payments = new PostgresPaymentRepository(database.DataSource);
        var transactionId = SettlementRows.NewTransactionId();
        var first = await NewPaymentAsync(transactionId);
        var second = await NewPaymentAsync(transactionId);

        await using var firstTransaction = await BeginAsync();
        Assert.Equal(
            PaymentRecordResult.Recorded,
            await payments.TryAddAsync(first, firstTransaction, CancellationToken));

        // The second transaction runs under its own application name, so its wait can be told apart from the waits of
        // tests running in parallel.
        var applicationName = $"lock-limit-{Guid.NewGuid():N}";
        await using var waiterDataSource = NpgsqlDataSource.Create(
            new NpgsqlConnectionStringBuilder(database.ConnectionString) { ApplicationName = applicationName }
                .ConnectionString);
        await using var secondTransaction =
            await new PostgresTransactionManager(waiterDataSource).BeginTransactionAsync(CancellationToken);
        Assert.Equal(DbLockResult.Acquired, await AcquireAsync(OrderLockId.Create(second.OrderId), secondTransaction));
        var secondInsert = payments.TryAddAsync(second, secondTransaction, CancellationToken);

        await WaitUntilLockedLongerThanTheLimitAsync(applicationName, secondInsert);

        await firstTransaction.CommitAsync();
        Assert.Equal(PaymentRecordResult.AlreadyRecorded, await secondInsert);
    }

    /// <summary>
    /// Waits until the server reports the session's statement waiting for a lock for twice the lock limit, the state the
    /// test needs, instead of sleeping for a fixed time and assuming the statement got there.
    /// </summary>
    private async Task WaitUntilLockedLongerThanTheLimitAsync(string applicationName, Task statement)
    {
        var limit = TimeSpan.FromSeconds(10);
        var stopwatch = Stopwatch.StartNew();
        while (!await database.ScalarAsync<bool>(
            """
            SELECT EXISTS (
                SELECT 1 FROM pg_stat_activity
                WHERE application_name = @applicationName
                  AND wait_event_type = 'Lock'
                  AND clock_timestamp() - query_start > @waited)
            """,
            ("applicationName", applicationName),
            ("waited", LockTimeout * 2)))
        {
            Assert.False(statement.IsCompleted, "The statement ended instead of waiting for the lock.");
            Assert.True(stopwatch.Elapsed < limit, $"The statement did not wait for a lock within {limit}.");
            await Task.Delay(TimeSpan.FromMilliseconds(20), CancellationToken);
        }

        Assert.False(statement.IsCompleted);
    }

    private Task<ITransaction> BeginAsync() => _transactionManager.BeginTransactionAsync(CancellationToken);

    private Task<DbLockResult> AcquireAsync(LockId lockId, ITransaction transaction) =>
        _lockProvider.AcquireAsync(lockId, transaction, CancellationToken);

    private async Task<RecordedPayment> NewPaymentAsync(string transactionId)
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        return SettlementRows.PaymentFor(await rows.AddAttemptAsync(), PaymentOutcome.Settled, transactionId);
    }
}
