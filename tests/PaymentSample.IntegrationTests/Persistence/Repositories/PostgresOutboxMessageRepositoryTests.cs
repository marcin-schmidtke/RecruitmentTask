using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Messages;
using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Infrastructure.Payments.Persistence.Repositories;
using PaymentSample.IntegrationTests.Infrastructure;

namespace PaymentSample.IntegrationTests.Persistence.Repositories;

public sealed class PostgresOutboxMessageRepositoryTests(TestDatabaseFixture database)
{
    private readonly PostgresPaymentRepository _payments = new(database.DataSource);
    private readonly PostgresRefundRepository _refunds = new();
    private readonly PostgresOutboxMessageRepository _outboxMessages = new();
    private readonly SettlementTestRepository _records = new(database);

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AddPaymentSettled_StoresTheEnvelopeInColumnsAndThePaymentIdInThePayload()
    {
        var payment = await AddPaymentAsync(PaymentOutcome.Settled);
        var message = PaymentSettled.For(payment, Guid.NewGuid(), SettlementRows.UtcTime);

        await database.InTransactionAsync(transaction => _outboxMessages.AddAsync(message, transaction, CancellationToken));

        await AssertOutboxMessageAsync(
            message,
            "PaymentSettled",
            $$"""{"paymentId": "{{payment.PaymentId:D}}"}""");
    }

    [Fact]
    public async Task AddExecuteRefund_StoresTheEnvelopeInColumnsAndTheRefundIdInThePayload()
    {
        var payment = await AddPaymentAsync(PaymentOutcome.Overpayment);
        var refund = Refund.ForOverpayment(payment, Guid.NewGuid(), SettlementRows.UtcTime);
        var message = ExecuteRefund.For(payment, refund, Guid.NewGuid(), SettlementRows.UtcTime);

        await database.InTransactionAsync(async transaction =>
        {
            await _refunds.AddAsync(refund, transaction, CancellationToken);
            await _outboxMessages.AddAsync(message, transaction, CancellationToken);
        });

        await AssertOutboxMessageAsync(
            message,
            "ExecuteRefund",
            $$"""{"refundId": "{{refund.RefundId:D}}"}""");
    }

    private async Task<RecordedPayment> AddPaymentAsync(PaymentOutcome outcome)
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var payment = SettlementRows.PaymentFor(await rows.AddAttemptAsync(), outcome);
        await database.InTransactionAsync(transaction => _payments.TryAddAsync(payment, transaction, CancellationToken));
        return payment;
    }

    /// <summary>
    /// Compares the payload as text of the stored <c>jsonb</c>, so it also checks there are no extra fields.
    /// </summary>
    private async Task AssertOutboxMessageAsync(OutboxMessage message, string expectedType, string expectedPayload)
    {
        var stored = await _records.FindOutboxMessageAsync(message.MessageId);

        Assert.NotNull(stored);
        Assert.Equal(
            (expectedType, message.OrderId, expectedPayload, SettlementRows.UtcTime),
            (stored.MessageType, stored.OrderId, stored.Payload, stored.CreatedDateTimeUtc));
    }
}
