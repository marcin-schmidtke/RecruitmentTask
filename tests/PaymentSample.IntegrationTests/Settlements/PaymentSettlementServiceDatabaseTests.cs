using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Core.Payments.Settlements.Results;
using PaymentSample.Core.Payments.Settlements.Services;
using PaymentSample.Infrastructure.Payments.Persistence.Locks;
using PaymentSample.Infrastructure.Payments.Persistence.Repositories;
using PaymentSample.Infrastructure.Payments.Persistence.Transactions;
using PaymentSample.IntegrationTests.Infrastructure;

namespace PaymentSample.IntegrationTests.Settlements;

/// <summary>
/// The settlement use case on the PostgreSQL infrastructure. Concurrent confirmations start together on a shared
/// signal and each one uses its own connection and transaction.
/// </summary>
public sealed class PaymentSettlementServiceDatabaseTests(TestDatabaseFixture database)
{
    private const int ConcurrentRequests = 8;
    private static readonly TimeSpan LockTimeout = TimeSpan.FromMilliseconds(500);

    private readonly PostgresTransactionManager _transactionManager = new(database.DataSource);
    private readonly PostgresDbLockProvider _lockProvider = new(
        Options.Create(new DbLockOptions { LockTimeout = LockTimeout }));
    private readonly SettlementTestRepository _records = new(database);

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RepeatedConfirmation_ReplaysTheStoredResult()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();
        var transactionId = SettlementRows.NewTransactionId();
        var first = await SettleAsync(attempt, transactionId);

        var repeated = await SettleAsync(attempt, transactionId);

        Assert.Equal(PaymentSettlementStatus.Settled, repeated.Status);
        Assert.True(repeated.Replayed);
        Assert.Equal(first.PaymentId, repeated.PaymentId);
        Assert.Single(await _records.PaymentsOfOrderAsync(rows.OrderId));
        Assert.Single(await _records.OutboxMessagesOfOrderAsync(rows.OrderId));
    }

    [Fact]
    public async Task ConcurrentDuplicates_RecordOnePaymentAndOneOutboxMessage()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();
        var transactionId = SettlementRows.NewTransactionId();

        var results = await SettleConcurrentlyAsync(
            Enumerable.Repeat(transactionId, ConcurrentRequests).Select(id => (attempt, id)));

        Assert.All(results, result => Assert.Equal(PaymentSettlementStatus.Settled, result.Status));
        Assert.Single(results, result => !result.Replayed);
        Assert.Single(results.Select(result => result.PaymentId).Distinct());
        var payment = Assert.Single(await _records.PaymentsOfOrderAsync(rows.OrderId));
        Assert.Equal((results[0].PaymentId!.Value, "Settled"), (payment.PaymentId, payment.Outcome));
        var message = Assert.Single(await _records.OutboxMessagesOfOrderAsync(rows.OrderId));
        Assert.Equal(("PaymentSettled", (Guid?)payment.PaymentId), (message.MessageType, message.PaymentId));
        Assert.Empty(await _records.RefundsOfOrderAsync(rows.OrderId));
    }

    [Fact]
    public async Task ConcurrentDifferentPaymentsOfTheFullAmount_SettleOnceAndRefundTheOther()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var firstAttempt = await rows.AddAttemptAsync();
        var secondAttempt = await rows.AddAttemptAsync();

        var results = await SettleConcurrentlyAsync(
        [
            (firstAttempt, SettlementRows.NewTransactionId()),
            (secondAttempt, SettlementRows.NewTransactionId()),
        ]);

        var settled = Assert.Single(results, result => result.Status == PaymentSettlementStatus.Settled);
        var overpayment = Assert.Single(results, result => result.Status == PaymentSettlementStatus.Overpayment);
        Assert.Equal(
            new[] { (settled.PaymentId!.Value, "Settled"), (overpayment.PaymentId!.Value, "Overpayment") }.Order(),
            (await _records.PaymentsOfOrderAsync(rows.OrderId)).Select(p => (p.PaymentId, p.Outcome)).Order());

        var refund = Assert.Single(await _records.RefundsOfOrderAsync(rows.OrderId));
        Assert.Equal(
            (overpayment.PaymentId!.Value, 50.00m, "PLN", "Pending"),
            (refund.PaymentId, refund.Amount, refund.Currency, refund.Status));
        var messages = await _records.OutboxMessagesOfOrderAsync(rows.OrderId);
        Assert.Equal(2, messages.Count);
        Assert.Contains(messages, m => m.MessageType == "PaymentSettled" && m.PaymentId == settled.PaymentId);
        Assert.Contains(messages, m => m.MessageType == "ExecuteRefund" && m.RefundId == refund.RefundId);
    }

    private PaymentSettlementService CreateService() =>
        new(
            _transactionManager,
            _lockProvider,
            new PostgresPaymentAttemptRepository(database.DataSource),
            new PostgresPaymentRepository(database.DataSource),
            new PostgresRefundRepository(),
            new PostgresOutboxMessageRepository(),
            TimeProvider.System,
            NullLogger<PaymentSettlementService>.Instance);

    private Task<PaymentSettlementResult> SettleAsync(PaymentAttempt attempt, string transactionId) =>
        CreateService().SettleAsync(
            new PaymentConfirmation(
                attempt.PaymentAttemptId,
                attempt.Provider,
                ProviderTransactionId.Create(transactionId),
                attempt.Amount),
            CancellationToken);

    private async Task<PaymentSettlementResult[]> SettleConcurrentlyAsync(
        IEnumerable<(PaymentAttempt Attempt, string TransactionId)> confirmations)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = confirmations
            .Select(confirmation => Task.Run(
                async () =>
                {
                    await start.Task;
                    return await SettleAsync(confirmation.Attempt, confirmation.TransactionId);
                },
                CancellationToken))
            .ToArray();

        start.SetResult();
        return await Task.WhenAll(requests);
    }
}
