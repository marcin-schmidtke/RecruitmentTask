using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using PaymentSample.Core.Payments.Locks;
using PaymentSample.Core.Payments.Settlements.Messages;
using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Core.Payments.Settlements.Persistence;
using PaymentSample.Core.Payments.Settlements.ReadModels;
using PaymentSample.Core.Payments.Settlements.Results;
using PaymentSample.Core.Payments.Transactions;

namespace PaymentSample.Core.Payments.Settlements.Services;

/// <summary>
/// The methods follow the settlement in the order it runs: a repeated confirmation, the checks without the order lock,
/// the decision under the lock, and the records of a settlement or an overpayment.
/// </summary>
public sealed class PaymentSettlementService(
    ITransactionManager transactionManager,
    IDbLockProvider lockProvider,
    IPaymentAttemptRepository attempts,
    IPaymentRepository payments,
    IRefundRepository refunds,
    IOutboxMessageRepository outboxMessages,
    TimeProvider timeProvider,
    ILogger<PaymentSettlementService> logger) : IPaymentSettlementService
{
    public async Task<PaymentSettlementResult> SettleAsync(
        PaymentConfirmation confirmation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(confirmation);

        // A provider repeats a notification until it is acknowledged, so a recorded payment is answered from the
        // database first, without taking the order lock.
        var recorded = await payments.FindByTransactionAsync(
            confirmation.Provider,
            confirmation.TransactionId,
            transaction: null,
            cancellationToken);
        if (recorded is not null)
        {
            return ReplayOrConflict(recorded, confirmation);
        }

        // The attempt names the order whose lock serializes the decision. A confirmation that can never be settled
        // gets its final answer here, without the lock.
        var attemptWithObligation = await attempts.FindWithObligationAsync(
            confirmation.PaymentAttemptId,
            transaction: null,
            cancellationToken);
        if (!TryAccept(attemptWithObligation, confirmation, out var rejection))
        {
            return rejection;
        }

        return await SettleUnderOrderLockAsync(attemptWithObligation.Attempt.OrderId, confirmation, cancellationToken);
    }

    /// <summary>
    /// The payment of the same provider and transaction id: the same confirmation again gets the result recorded the
    /// first time; the same transaction with another attempt or amount is a conflict for a person to resolve.
    /// </summary>
    private PaymentSettlementResult ReplayOrConflict(
        RecordedPayment payment,
        PaymentConfirmation confirmation)
    {
        var isSameConfirmation = payment.PaymentAttemptId == confirmation.PaymentAttemptId
            && payment.Amount == confirmation.Amount;
        if (!isSameConfirmation)
        {
            logger.ConfirmationConflict(
                payment.Provider,
                payment.TransactionId,
                payment.PaymentId,
                payment.PaymentAttemptId,
                payment.Amount,
                confirmation.PaymentAttemptId,
                confirmation.Amount);
            return PaymentSettlementResult.Conflict();
        }

        logger.ConfirmationReplayed(payment.Provider, payment.TransactionId, payment.PaymentId);
        return ToReplayedResult(payment);
    }

    /// <summary>
    /// Every outcome is mapped explicitly: a new one fails instead of being replayed as another outcome.
    /// </summary>
    private static PaymentSettlementResult ToReplayedResult(RecordedPayment payment)
    {
        if (payment.Outcome == PaymentOutcome.Settled)
        {
            return PaymentSettlementResult.Settled(payment.PaymentId, replayed: true);
        }

        if (payment.Outcome == PaymentOutcome.Overpayment)
        {
            return PaymentSettlementResult.Overpayment(payment.PaymentId, replayed: true);
        }

        throw new UnreachableException($"Payment outcome {payment.Outcome} has no settlement result.");
    }

    /// <summary>
    /// Accepts a confirmation that belongs to an existing attempt and pays its order's obligation in full. A rejection
    /// is logged and final: repeating the same confirmation cannot change it.
    /// </summary>
    private bool TryAccept(
        [NotNullWhen(true)] PaymentAttemptWithObligation? attemptWithObligation,
        PaymentConfirmation confirmation,
        [NotNullWhen(false)] out PaymentSettlementResult? rejection)
    {
        if (attemptWithObligation is null)
        {
            logger.AttemptNotFound(
                confirmation.PaymentAttemptId,
                confirmation.Provider,
                confirmation.TransactionId);
            rejection = PaymentSettlementResult.AttemptNotFound();
            return false;
        }

        var (attempt, obligation) = (attemptWithObligation.Attempt, attemptWithObligation.Obligation);
        if (!attempt.Matches(confirmation.Provider, confirmation.Amount))
        {
            logger.AttemptMismatch(
                confirmation.Provider,
                confirmation.TransactionId,
                confirmation.Amount,
                confirmation.PaymentAttemptId,
                attempt.Provider,
                attempt.Amount);
            rejection = PaymentSettlementResult.Mismatch();
            return false;
        }

        if (!obligation.Matches(confirmation.Amount))
        {
            logger.ObligationMismatch(
                confirmation.Provider,
                confirmation.TransactionId,
                confirmation.Amount,
                obligation.OrderId,
                obligation.Amount);
            rejection = PaymentSettlementResult.Mismatch();
            return false;
        }

        rejection = null;
        return true;
    }

    /// <summary>
    /// Decides under the order lock whether the payment settles the obligation or overpays it. Disposing the
    /// transaction without a commit, e.g. after a lock timeout or a rejection, rolls it back and releases the lock.
    /// </summary>
    private async Task<PaymentSettlementResult> SettleUnderOrderLockAsync(
        Guid orderId,
        PaymentConfirmation confirmation,
        CancellationToken cancellationToken)
    {
        await using var transaction = await transactionManager.BeginTransactionAsync(cancellationToken);

        var lockResult = await lockProvider.AcquireAsync(OrderLockId.Create(orderId), transaction, cancellationToken);
        if (lockResult == DbLockResult.Timeout)
        {
            logger.LockTimeout(orderId, confirmation.Provider, confirmation.TransactionId);
            return PaymentSettlementResult.LockTimeout();
        }

        // Read again under the order lock: the first check ran without it, and the attempt or the obligation may have
        // changed since.
        var attemptWithObligation = await attempts.FindWithObligationAsync(
            confirmation.PaymentAttemptId,
            transaction,
            cancellationToken);
        if (!TryAccept(attemptWithObligation, confirmation, out var rejection))
        {
            return rejection;
        }

        var attempt = attemptWithObligation.Attempt;
        if (attempt.OrderId != orderId)
        {
            throw new InvalidOperationException(
                $"Attempt {attempt.PaymentAttemptId} moved from order {orderId} to {attempt.OrderId} "
                + "while its confirmation was being settled.");
        }

        var paymentsOfOrder = await payments.ListByOrderAsync(orderId, transaction, cancellationToken);
        if (paymentsOfOrder.SingleOrDefault(payment => payment.PaymentAttemptId == attempt.PaymentAttemptId)
            is { } paymentOfAttempt)
        {
            return ReplayOrConflictForPaidAttempt(paymentOfAttempt, confirmation);
        }

        // The obligation is settled by the order's settling payment; it is not stored on the obligation.
        var isObligationSettled = paymentsOfOrder.Any(payment => payment.Outcome == PaymentOutcome.Settled);
        return isObligationSettled
            ? await RecordOverpaymentAsync(attempt, confirmation, transaction, cancellationToken)
            : await RecordSettlementAsync(attempt, confirmation, transaction, cancellationToken);
    }

    /// <summary>
    /// One attempt is one provider transaction. The payment of the confirmed transaction was recorded by a concurrent
    /// request since the first search, and is replayed, not recorded as an overpayment. A payment of another
    /// transaction is not an overpayment either, but data that contradict the records: only another attempt of the
    /// order can overpay it.
    /// </summary>
    private PaymentSettlementResult ReplayOrConflictForPaidAttempt(
        RecordedPayment paymentOfAttempt,
        PaymentConfirmation confirmation)
    {
        // The provider is the attempt's, which the confirmation has already been checked to match.
        if (paymentOfAttempt.TransactionId == confirmation.TransactionId)
        {
            return ReplayOrConflict(paymentOfAttempt, confirmation);
        }

        logger.AttemptAlreadyPaid(
            confirmation.Provider,
            confirmation.TransactionId,
            confirmation.PaymentAttemptId,
            paymentOfAttempt.PaymentId,
            paymentOfAttempt.TransactionId);
        return PaymentSettlementResult.Conflict();
    }

    /// <summary>
    /// Records the payment that settles the obligation and <see cref="PaymentSettled"/> in one transaction, then commits it.
    /// </summary>
    private async Task<PaymentSettlementResult> RecordSettlementAsync(
        PaymentAttempt attempt,
        PaymentConfirmation confirmation,
        ITransaction transaction,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var payment = CreatePayment(attempt, confirmation.TransactionId, PaymentOutcome.Settled, now);
        if (await payments.TryAddAsync(payment, transaction, cancellationToken) == PaymentRecordResult.AlreadyRecorded)
        {
            return await ReplayOrConflictWithConcurrentPaymentAsync(confirmation, transaction, cancellationToken);
        }

        await outboxMessages.AddAsync(
            PaymentSettled.For(payment, Guid.CreateVersion7(now), now.UtcDateTime),
            transaction,
            cancellationToken);
        await transaction.CommitAsync();

        logger.PaymentSettled(payment.PaymentId, payment.Provider, payment.TransactionId, payment.OrderId);
        return PaymentSettlementResult.Settled(payment.PaymentId, replayed: false);
    }

    /// <summary>
    /// Records the overpayment, its pending refund and <see cref="ExecuteRefund"/> in one transaction, then commits it.
    /// </summary>
    private async Task<PaymentSettlementResult> RecordOverpaymentAsync(
        PaymentAttempt attempt,
        PaymentConfirmation confirmation,
        ITransaction transaction,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var payment = CreatePayment(attempt, confirmation.TransactionId, PaymentOutcome.Overpayment, now);
        if (await payments.TryAddAsync(payment, transaction, cancellationToken) == PaymentRecordResult.AlreadyRecorded)
        {
            return await ReplayOrConflictWithConcurrentPaymentAsync(confirmation, transaction, cancellationToken);
        }

        var refund = Refund.ForOverpayment(payment, Guid.CreateVersion7(now), now.UtcDateTime);
        await refunds.AddAsync(refund, transaction, cancellationToken);
        await outboxMessages.AddAsync(
            ExecuteRefund.For(payment, refund, Guid.CreateVersion7(now), now.UtcDateTime),
            transaction,
            cancellationToken);
        await transaction.CommitAsync();

        logger.Overpayment(
            payment.PaymentId,
            payment.Provider,
            payment.TransactionId,
            payment.OrderId,
            payment.Amount,
            refund.RefundId);
        return PaymentSettlementResult.Overpayment(payment.PaymentId, replayed: false);
    }

    /// <summary>
    /// Takes provider and amount from the attempt, which the confirmation has already been checked to match.
    /// </summary>
    private static RecordedPayment CreatePayment(
        PaymentAttempt attempt,
        ProviderTransactionId transactionId,
        PaymentOutcome outcome,
        DateTimeOffset now) =>
        new(
            Guid.CreateVersion7(now),
            attempt.PaymentAttemptId,
            attempt.OrderId,
            attempt.Provider,
            transactionId,
            attempt.Amount,
            outcome,
            now.UtcDateTime);

    /// <summary>
    /// The unique key of the provider and transaction id reports a payment of the same transaction recorded since the
    /// first search for another attempt, also of another order, which the order lock does not cover. The payment is
    /// read in the same transaction: in READ COMMITTED a concurrent commit is visible.
    /// </summary>
    private async Task<PaymentSettlementResult> ReplayOrConflictWithConcurrentPaymentAsync(
        PaymentConfirmation confirmation,
        ITransaction transaction,
        CancellationToken cancellationToken)
    {
        var recorded = await payments.FindByTransactionAsync(
                confirmation.Provider,
                confirmation.TransactionId,
                transaction,
                cancellationToken)
            ?? throw new InvalidOperationException(
                $"Payment ({confirmation.Provider}, {confirmation.TransactionId}) was reported as already recorded but "
                + "cannot be read.");

        return ReplayOrConflict(recorded, confirmation);
    }
}
