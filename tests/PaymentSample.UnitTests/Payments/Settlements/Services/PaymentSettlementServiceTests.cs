using Microsoft.Extensions.Logging;
using NSubstitute;
using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Locks;
using PaymentSample.Core.Payments.Settlements.ReadModels;
using PaymentSample.Core.Payments.Settlements.Messages;
using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Core.Payments.Settlements.Persistence;
using PaymentSample.Core.Payments.Settlements.Results;
using PaymentSample.Core.Payments.Settlements.Services;
using PaymentSample.Core.Payments.Transactions;

namespace PaymentSample.UnitTests.Payments.Settlements.Services;

/// <summary>
/// The decision table of the settlement. A confirmation names its attempt by id and its payment by the provider and
/// transaction id:
/// <list type="bullet">
/// <item>the same transaction again is replayed, or a conflict when its attempt or amount differ;</item>
/// <item>another transaction of an attempt that is already paid is a conflict: one attempt is one transaction;</item>
/// <item>a new transaction of an unpaid attempt settles the order, or overpays it when the order is already settled.</item>
/// </list>
/// </summary>
public sealed class PaymentSettlementServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly Guid _orderId = Guid.NewGuid();
    private readonly ProviderTransactionId _transactionId = ProviderTransactionId.Create("TX-001");
    private readonly PaymentAttempt _attempt;

    private readonly ITransactionManager _transactionManager = Substitute.For<ITransactionManager>();
    private readonly ITransaction _transaction = Substitute.For<ITransaction>();
    private readonly IDbLockProvider _lockProvider = Substitute.For<IDbLockProvider>();
    private readonly IPaymentAttemptRepository _attempts = Substitute.For<IPaymentAttemptRepository>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly IRefundRepository _refunds = Substitute.For<IRefundRepository>();
    private readonly IOutboxMessageRepository _outbox = Substitute.For<IOutboxMessageRepository>();
    private readonly TimeProvider _timeProvider = Substitute.For<TimeProvider>();
    private readonly RecordingLogger<PaymentSettlementService> _logger = new();

    private readonly List<RecordedPayment> _addedPayments = [];
    private readonly List<Refund> _addedRefunds = [];
    private readonly List<OutboxMessage> _addedMessages = [];

    public PaymentSettlementServiceTests()
    {
        _attempt = new PaymentAttempt(Guid.NewGuid(), _orderId, PaymentProvider.PayU, Pln(50m));

        _transactionManager.BeginTransactionAsync(CancellationToken).ReturnsForAnyArgs(_transaction);
        _lockProvider.AcquireAsync(default!, default!, CancellationToken).ReturnsForAnyArgs(DbLockResult.Acquired);
        ReturnAttempt(WithObligation(_attempt, Pln(50m)));
        _payments
            .FindByTransactionAsync(default!, default!, default, CancellationToken)
            .ReturnsForAnyArgs((RecordedPayment?)null);
        ReturnPaymentsOfOrder();
        _payments
            .TryAddAsync(Arg.Do<RecordedPayment>(_addedPayments.Add), Arg.Any<ITransaction>(), Arg.Any<CancellationToken>())
            .Returns(PaymentRecordResult.Recorded);
        _refunds.AddAsync(Arg.Do<Refund>(_addedRefunds.Add), Arg.Any<ITransaction>(), Arg.Any<CancellationToken>());
        _outbox.AddAsync(Arg.Do<OutboxMessage>(_addedMessages.Add), Arg.Any<ITransaction>(), Arg.Any<CancellationToken>());
        _timeProvider.GetUtcNow().Returns(Now);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private static Money Pln(decimal value) => new(value, Currency.PLN);

    private PaymentSettlementService CreateService() =>
        new(
            _transactionManager,
            _lockProvider,
            _attempts,
            _payments,
            _refunds,
            _outbox,
            _timeProvider,
            _logger);

    private Task<PaymentSettlementResult> SettleAsync(
        Guid? paymentAttemptId = null,
        PaymentProvider? provider = null,
        decimal amount = 50m) =>
        CreateService().SettleAsync(
            new PaymentConfirmation(
                paymentAttemptId ?? _attempt.PaymentAttemptId,
                provider ?? PaymentProvider.PayU,
                _transactionId,
                Pln(amount)),
            CancellationToken);

    private static PaymentAttemptWithObligation WithObligation(PaymentAttempt attempt, Money obligationAmount) =>
        new(attempt, new PaymentObligation(attempt.OrderId, obligationAmount));

    /// <summary>Another attempt of the confirmation's order.</summary>
    private PaymentAttempt AnotherAttemptOfTheOrder() =>
        new(Guid.NewGuid(), _orderId, PaymentProvider.PayU, Pln(50m));

    /// <summary>A payment recorded for <paramref name="attempt"/>, by default the attempt of the confirmation.</summary>
    private RecordedPayment Recorded(
        PaymentOutcome outcome,
        decimal amount = 50m,
        PaymentAttempt? attempt = null,
        string? transactionId = null) =>
        new(
            Guid.NewGuid(),
            (attempt ?? _attempt).PaymentAttemptId,
            (attempt ?? _attempt).OrderId,
            PaymentProvider.PayU,
            transactionId is null ? _transactionId : ProviderTransactionId.Create(transactionId),
            Pln(amount),
            outcome,
            DomainTestData.UtcTime);

    /// <summary>
    /// The attempt found by its id: the first value for the check before the order lock, the next ones for the read
    /// under the order lock.
    /// </summary>
    private void ReturnAttempt(params PaymentAttemptWithObligation?[] results) =>
        _attempts
            .FindWithObligationAsync(default, default, CancellationToken)
            .ReturnsForAnyArgs(
                call => call.Arg<Guid>() == _attempt.PaymentAttemptId ? results[0] : null,
                NextAttempts(results));

    private Func<NSubstitute.Core.CallInfo, PaymentAttemptWithObligation?>[] NextAttempts(
        PaymentAttemptWithObligation?[] results) =>
        results[1..]
            .Select(result => (Func<NSubstitute.Core.CallInfo, PaymentAttemptWithObligation?>)(call =>
                call.Arg<Guid>() == _attempt.PaymentAttemptId ? result : null))
            .ToArray();

    /// <summary>
    /// The payment found by provider and transaction id: the first value for the search before the order lock, the next
    /// one for the search after a duplicate on insert.
    /// </summary>
    private void ReturnPaymentOfTransaction(params RecordedPayment?[] results) =>
        _payments
            .FindByTransactionAsync(PaymentProvider.PayU, _transactionId, default, CancellationToken)
            .ReturnsForAnyArgs(results[0], results[1..]);

    /// <summary>The payments of the order read under the order lock.</summary>
    private void ReturnPaymentsOfOrder(params RecordedPayment[] paymentsOfOrder) =>
        _payments
            .ListByOrderAsync(default, default, CancellationToken)
            .ReturnsForAnyArgs(paymentsOfOrder);

    private async Task AssertNothingWrittenAsync()
    {
        await _payments.DidNotReceiveWithAnyArgs().TryAddAsync(default!, default!, CancellationToken);
        await _refunds.DidNotReceiveWithAnyArgs().AddAsync(default!, default!, CancellationToken);
        await _outbox.DidNotReceiveWithAnyArgs().AddAsync(default!, default!, CancellationToken);
        await _transaction.DidNotReceiveWithAnyArgs().CommitAsync();
    }

    private Task AssertNoTransactionAsync() =>
        _transactionManager.DidNotReceiveWithAnyArgs().BeginTransactionAsync(CancellationToken);

    // A new transaction of an unpaid attempt, with data matching the attempt and an open obligation, settles it.
    [Fact]
    public async Task FirstPayment_SettlesObligationAndRecordsPaymentSettled()
    {
        var result = await SettleAsync();

        var payment = Assert.Single(_addedPayments);
        Assert.Equal(PaymentSettlementStatus.Settled, result.Status);
        Assert.Equal(payment.PaymentId, result.PaymentId);
        Assert.False(result.Replayed);
        Assert.Same(PaymentOutcome.Settled, payment.Outcome);
        Assert.Equal(_attempt.PaymentAttemptId, payment.PaymentAttemptId);
        Assert.Equal(_orderId, payment.OrderId);
        Assert.Same(PaymentProvider.PayU, payment.Provider);
        Assert.Equal(_transactionId, payment.TransactionId);
        Assert.Equal(Pln(50.00m), payment.Amount);
        Assert.Equal(Now.UtcDateTime, payment.RecordedDateTimeUtc);

        var message = Assert.IsType<PaymentSettled>(Assert.Single(_addedMessages));
        Assert.Equal(_orderId, message.OrderId);
        Assert.Equal(payment.PaymentId, message.PaymentId);
        Assert.NotEqual(payment.PaymentId, message.MessageId);
        Assert.Equal(Now.UtcDateTime, message.CreatedDateTimeUtc);

        Assert.Empty(_addedRefunds);
        await _transaction.Received(1).CommitAsync();
        await _transaction.Received(1).DisposeAsync();
        Assert.Equal(LogLevel.Information, _logger.Single("PaymentSettled").Level);
    }

    // The order is settled by another attempt; this attempt is unpaid, so its payment is an overpayment.
    [Fact]
    public async Task UnpaidAttemptOfASettledOrder_IsOverpaymentWithPendingRefundAndExecuteRefund()
    {
        ReturnPaymentsOfOrder(Recorded(PaymentOutcome.Settled, attempt: AnotherAttemptOfTheOrder(), transactionId: "TX-OTHER"));

        var result = await SettleAsync();

        var payment = Assert.Single(_addedPayments);
        Assert.Equal(PaymentSettlementStatus.Overpayment, result.Status);
        Assert.Equal(payment.PaymentId, result.PaymentId);
        Assert.False(result.Replayed);
        Assert.Same(PaymentOutcome.Overpayment, payment.Outcome);
        Assert.Equal(_attempt.PaymentAttemptId, payment.PaymentAttemptId);

        var refund = Assert.Single(_addedRefunds);
        Assert.Equal(payment.PaymentId, refund.PaymentId);
        Assert.Equal(payment.Amount, refund.Amount);
        Assert.Same(RefundStatus.Pending, refund.Status);

        var message = Assert.IsType<ExecuteRefund>(Assert.Single(_addedMessages));
        Assert.Equal(_orderId, message.OrderId);
        Assert.Equal(refund.RefundId, message.RefundId);

        await _payments.Received(1).TryAddAsync(payment, _transaction, Arg.Any<CancellationToken>());
        await _refunds.Received(1).AddAsync(refund, _transaction, Arg.Any<CancellationToken>());
        await _outbox.Received(1).AddAsync(message, _transaction, Arg.Any<CancellationToken>());
        await _transaction.Received(1).CommitAsync();
        Assert.Equal(LogLevel.Warning, _logger.Single("Overpayment").Level);
    }

    // The same transaction with the same attempt and amount is a repeated confirmation, answered without the order lock.
    [Theory]
    [InlineData(1, PaymentSettlementStatus.Settled)]
    [InlineData(2, PaymentSettlementStatus.Overpayment)]
    public async Task SameTransactionRecorded_IsReplayedWithoutTransaction(
        short outcomeCode,
        PaymentSettlementStatus expectedStatus)
    {
        var recorded = Recorded(PaymentOutcome.FromCode(outcomeCode));
        ReturnPaymentOfTransaction(recorded);

        var result = await SettleAsync(amount: 50.000m);

        Assert.Equal(expectedStatus, result.Status);
        Assert.Equal(recorded.PaymentId, result.PaymentId);
        Assert.True(result.Replayed);
        await AssertNoTransactionAsync();
        await AssertNothingWrittenAsync();
    }

    // The same transaction recorded for another attempt or with another amount is a conflict.
    [Fact]
    public async Task SameTransactionRecordedForAnotherAttempt_IsConflict()
    {
        var anotherAttempt = new PaymentAttempt(Guid.NewGuid(), _orderId, PaymentProvider.PayU, Pln(50m));
        ReturnPaymentOfTransaction(Recorded(PaymentOutcome.Settled, attempt: anotherAttempt));

        var result = await SettleAsync();

        Assert.Equal(PaymentSettlementStatus.Conflict, result.Status);
        Assert.Null(result.PaymentId);
        await AssertNoTransactionAsync();
        await AssertNothingWrittenAsync();
        Assert.Equal(LogLevel.Warning, _logger.Single("ConfirmationConflict").Level);
    }

    [Fact]
    public async Task SameTransactionRecordedWithAnotherAmount_IsConflict()
    {
        ReturnPaymentOfTransaction(Recorded(PaymentOutcome.Settled));

        var result = await SettleAsync(amount: 50.01m);

        Assert.Equal(PaymentSettlementStatus.Conflict, result.Status);
        await AssertNoTransactionAsync();
        await AssertNothingWrittenAsync();
    }

    // A concurrent request recorded the transaction for this attempt between the first search and the order lock.
    [Fact]
    public async Task SameTransactionRecordedBeforeOrderLock_IsReplayedWithoutWriting()
    {
        var recorded = Recorded(PaymentOutcome.Settled);
        ReturnPaymentsOfOrder(recorded);

        var result = await SettleAsync();

        Assert.Equal(PaymentSettlementStatus.Settled, result.Status);
        Assert.Equal(recorded.PaymentId, result.PaymentId);
        Assert.True(result.Replayed);
        await AssertNothingWrittenAsync();
        await _transaction.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task SameTransactionRecordedBeforeOrderLockWithAnotherAmount_IsConflict()
    {
        ReturnPaymentsOfOrder(Recorded(PaymentOutcome.Settled, amount: 60m));

        var result = await SettleAsync();

        Assert.Equal(PaymentSettlementStatus.Conflict, result.Status);
        await AssertNothingWrittenAsync();
    }

    // One attempt is one provider transaction, so another transaction of a paid attempt is not an overpayment.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AnotherTransactionOfAPaidAttempt_IsConflictWithoutWriting(short outcomeOfAttemptPayment)
    {
        var outcome = PaymentOutcome.FromCode(outcomeOfAttemptPayment);
        var paymentOfAttempt = Recorded(outcome, transactionId: "TX-OTHER");
        // An overpaying attempt implies a settling payment of another attempt.
        ReturnPaymentsOfOrder(outcome == PaymentOutcome.Settled
            ? [paymentOfAttempt]
            : [Recorded(PaymentOutcome.Settled, attempt: AnotherAttemptOfTheOrder(), transactionId: "TX-SETTLING"), paymentOfAttempt]);

        var result = await SettleAsync();

        Assert.Equal(PaymentSettlementStatus.Conflict, result.Status);
        Assert.Null(result.PaymentId);
        await AssertNothingWrittenAsync();
        await _transaction.Received(1).DisposeAsync();
        var entry = _logger.Single("AttemptAlreadyPaid");
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("TX-OTHER", entry.Message, StringComparison.Ordinal);
    }

    // The insert finds the transaction recorded by a concurrent request, e.g. for an attempt of another order, which
    // the order lock does not serialize; the unique key of the transaction reports it without an exception.
    [Fact]
    public async Task SameTransactionRecordedConcurrently_IsReplayedWithoutMessages()
    {
        var recorded = Recorded(PaymentOutcome.Settled);
        ReturnPaymentOfTransaction(null, recorded);
        _payments.TryAddAsync(default!, default!, CancellationToken).ReturnsForAnyArgs(PaymentRecordResult.AlreadyRecorded);

        var result = await SettleAsync();

        Assert.Equal(PaymentSettlementStatus.Settled, result.Status);
        Assert.Equal(recorded.PaymentId, result.PaymentId);
        Assert.True(result.Replayed);
        await _refunds.DidNotReceiveWithAnyArgs().AddAsync(default!, default!, CancellationToken);
        await _outbox.DidNotReceiveWithAnyArgs().AddAsync(default!, default!, CancellationToken);
        await _transaction.DidNotReceiveWithAnyArgs().CommitAsync();
    }

    // Under the order lock only the payment of the attempt decides. The same transaction recorded for another attempt,
    // of another order or of this one since the first search, is found by the unique key on insert.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SameTransactionRecordedForAnotherAttemptAfterTheFirstSearch_IsConflictAfterTheInsert(bool sameOrder)
    {
        var anotherAttempt = new PaymentAttempt(
            Guid.NewGuid(),
            sameOrder ? _orderId : Guid.NewGuid(),
            PaymentProvider.PayU,
            Pln(50m));
        var recordedForAnotherAttempt = Recorded(PaymentOutcome.Settled, attempt: anotherAttempt);
        ReturnPaymentOfTransaction(null, recordedForAnotherAttempt);
        ReturnPaymentsOfOrder(sameOrder ? [recordedForAnotherAttempt] : []);
        _payments.TryAddAsync(default!, default!, CancellationToken).ReturnsForAnyArgs(PaymentRecordResult.AlreadyRecorded);

        var result = await SettleAsync();

        Assert.Equal(PaymentSettlementStatus.Conflict, result.Status);
        await _refunds.DidNotReceiveWithAnyArgs().AddAsync(default!, default!, CancellationToken);
        await _outbox.DidNotReceiveWithAnyArgs().AddAsync(default!, default!, CancellationToken);
        await _transaction.DidNotReceiveWithAnyArgs().CommitAsync();
        Assert.Equal(LogLevel.Warning, _logger.Single("ConfirmationConflict").Level);
    }

    [Fact]
    public async Task UnknownAttempt_IsAttemptNotFoundWithoutTransaction()
    {
        var result = await SettleAsync(paymentAttemptId: Guid.NewGuid());

        Assert.Equal(PaymentSettlementStatus.AttemptNotFound, result.Status);
        await AssertNoTransactionAsync();
        await AssertNothingWrittenAsync();
        Assert.Equal(LogLevel.Warning, _logger.Single("AttemptNotFound").Level);
    }

    [Fact]
    public async Task ProviderOtherThanAttempts_IsMismatchWithoutTransaction()
    {
        var result = await SettleAsync(provider: PaymentProvider.Przelewy24);

        Assert.Equal(PaymentSettlementStatus.Mismatch, result.Status);
        await AssertNoTransactionAsync();
        await AssertNothingWrittenAsync();
        Assert.Equal(LogLevel.Warning, _logger.Single("AttemptMismatch").Level);
    }

    [Fact]
    public async Task AmountOtherThanAttempts_IsMismatchAndNotRounded()
    {
        var result = await SettleAsync(amount: 50.01m);

        Assert.Equal(PaymentSettlementStatus.Mismatch, result.Status);
        await AssertNoTransactionAsync();
        await AssertNothingWrittenAsync();
    }

    [Fact]
    public async Task AttemptNotMatchingObligation_IsMismatchWithoutTransaction()
    {
        ReturnAttempt(WithObligation(_attempt, Pln(60m)));

        var result = await SettleAsync();

        Assert.Equal(PaymentSettlementStatus.Mismatch, result.Status);
        await AssertNoTransactionAsync();
        await AssertNothingWrittenAsync();
        Assert.Equal(LogLevel.Warning, _logger.Single("ObligationMismatch").Level);
    }

    // The first check runs without the order lock; what it read may change before the lock is taken.
    [Fact]
    public async Task ObligationChangedBeforeOrderLock_IsMismatchWithoutWriting()
    {
        ReturnAttempt(WithObligation(_attempt, Pln(50m)), WithObligation(_attempt, Pln(60m)));

        var result = await SettleAsync();

        Assert.Equal(PaymentSettlementStatus.Mismatch, result.Status);
        await AssertNothingWrittenAsync();
        await _transaction.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task AttemptRemovedBeforeOrderLock_IsAttemptNotFoundWithoutWriting()
    {
        ReturnAttempt(WithObligation(_attempt, Pln(50m)), null);

        var result = await SettleAsync();

        Assert.Equal(PaymentSettlementStatus.AttemptNotFound, result.Status);
        await AssertNothingWrittenAsync();
    }

    [Fact]
    public async Task AttemptMovedToAnotherOrderBeforeOrderLock_ThrowsWithoutWriting()
    {
        var moved = new PaymentAttempt(_attempt.PaymentAttemptId, Guid.NewGuid(), PaymentProvider.PayU, Pln(50m));
        ReturnAttempt(WithObligation(_attempt, Pln(50m)), WithObligation(moved, Pln(50m)));

        await Assert.ThrowsAsync<InvalidOperationException>(() => SettleAsync());

        await AssertNothingWrittenAsync();
        await _transaction.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task AmountWithTrailingZeros_IsTheSameAmount()
    {
        var result = await SettleAsync(amount: 50.000m);

        Assert.Equal(PaymentSettlementStatus.Settled, result.Status);
        var payment = Assert.Single(_addedPayments);
        Assert.Equal(Pln(50.00m), payment.Amount);
        Assert.Equal(PaymentAmountRules.Scale, payment.Amount.Value.Scale);
    }

    [Fact]
    public async Task OrderLockTimeout_IsLockTimeoutWithoutWrites()
    {
        _lockProvider.AcquireAsync(default!, default!, CancellationToken).ReturnsForAnyArgs(DbLockResult.Timeout);

        var result = await SettleAsync();

        Assert.Equal(PaymentSettlementStatus.LockTimeout, result.Status);
        await _payments.DidNotReceiveWithAnyArgs()
            .ListByOrderAsync(default, default, CancellationToken);
        await AssertNothingWrittenAsync();
        await _transaction.Received(1).DisposeAsync();
        Assert.Equal(LogLevel.Warning, _logger.Single("LockTimeout").Level);
    }

    [Fact]
    public async Task OrderLock_IsTakenOnTheAttemptsOrderBeforeTheDecision()
    {
        await SettleAsync();

        Received.InOrder(() =>
        {
            _payments.FindByTransactionAsync(PaymentProvider.PayU, _transactionId, null, Arg.Any<CancellationToken>());
            _attempts.FindWithObligationAsync(_attempt.PaymentAttemptId, null, Arg.Any<CancellationToken>());
            _transactionManager.BeginTransactionAsync(Arg.Any<CancellationToken>());
            _lockProvider.AcquireAsync(
                Arg.Is<LockId>(lockId => lockId.Name == $"lock_order_{_orderId:D}"),
                _transaction,
                Arg.Any<CancellationToken>());
            _attempts.FindWithObligationAsync(_attempt.PaymentAttemptId, _transaction, Arg.Any<CancellationToken>());
            _payments.ListByOrderAsync(_orderId, _transaction, Arg.Any<CancellationToken>());
            _payments.TryAddAsync(Arg.Any<RecordedPayment>(), _transaction, Arg.Any<CancellationToken>());
            _outbox.AddAsync(Arg.Any<PaymentSettled>(), _transaction, Arg.Any<CancellationToken>());
            _transaction.CommitAsync();
        });
    }

    [Fact]
    public async Task MissingConfirmation_IsRejectedBeforeAnyCall()
    {
        var exception = await Assert.ThrowsAsync<ArgumentNullException>(
            () => CreateService().SettleAsync(null!, CancellationToken));

        Assert.Equal("confirmation", exception.ParamName);
        await _payments.DidNotReceiveWithAnyArgs().FindByTransactionAsync(default!, default!, default, CancellationToken);
    }
}
