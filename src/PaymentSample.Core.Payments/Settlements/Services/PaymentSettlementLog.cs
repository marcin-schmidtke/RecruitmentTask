using Microsoft.Extensions.Logging;

namespace PaymentSample.Core.Payments.Settlements.Services;

/// <summary>
/// Log events of <see cref="PaymentSettlementService"/>. A warning marks a case that needs a person's attention: money
/// to return, or a confirmation whose data contradict the records.
/// </summary>
internal static partial class PaymentSettlementLog
{
    [LoggerMessage(
        EventId = PaymentLogEvents.PaymentSettled,
        Level = LogLevel.Information,
        Message = "Payment {PaymentId} of {Provider} transaction {TransactionId} settled the obligation of order {OrderId}.")]
    public static partial void PaymentSettled(
        this ILogger logger,
        Guid paymentId,
        PaymentProvider provider,
        ProviderTransactionId transactionId,
        Guid orderId);

    [LoggerMessage(
        EventId = PaymentLogEvents.Overpayment,
        Level = LogLevel.Warning,
        Message = "Payment {PaymentId} of {Provider} transaction {TransactionId} overpaid the settled order {OrderId} "
            + "by {Amount}; refund {RefundId} is pending.")]
    public static partial void Overpayment(
        this ILogger logger,
        Guid paymentId,
        PaymentProvider provider,
        ProviderTransactionId transactionId,
        Guid orderId,
        Money amount,
        Guid refundId);

    [LoggerMessage(
        EventId = PaymentLogEvents.ConfirmationReplayed,
        Level = LogLevel.Debug,
        Message = "The confirmation of {Provider} transaction {TransactionId} repeats payment {PaymentId}.")]
    public static partial void ConfirmationReplayed(
        this ILogger logger,
        PaymentProvider provider,
        ProviderTransactionId transactionId,
        Guid paymentId);

    [LoggerMessage(
        EventId = PaymentLogEvents.ConfirmationConflict,
        Level = LogLevel.Warning,
        Message = "{Provider} transaction {TransactionId} is recorded as payment {PaymentId} of attempt "
            + "{RecordedPaymentAttemptId} for {RecordedAmount}, but was confirmed for attempt {PaymentAttemptId} "
            + "for {Amount}.")]
    public static partial void ConfirmationConflict(
        this ILogger logger,
        PaymentProvider provider,
        ProviderTransactionId transactionId,
        Guid paymentId,
        Guid recordedPaymentAttemptId,
        Money recordedAmount,
        Guid paymentAttemptId,
        Money amount);

    [LoggerMessage(
        EventId = PaymentLogEvents.AttemptAlreadyPaid,
        Level = LogLevel.Warning,
        Message = "{Provider} transaction {TransactionId} confirms attempt {PaymentAttemptId}, which is already paid by "
            + "payment {PaymentId} of transaction {RecordedTransactionId}.")]
    public static partial void AttemptAlreadyPaid(
        this ILogger logger,
        PaymentProvider provider,
        ProviderTransactionId transactionId,
        Guid paymentAttemptId,
        Guid paymentId,
        ProviderTransactionId recordedTransactionId);

    [LoggerMessage(
        EventId = PaymentLogEvents.AttemptNotFound,
        Level = LogLevel.Warning,
        Message = "No payment attempt {PaymentAttemptId} exists for {Provider} transaction {TransactionId}.")]
    public static partial void AttemptNotFound(
        this ILogger logger,
        Guid paymentAttemptId,
        PaymentProvider provider,
        ProviderTransactionId transactionId);

    [LoggerMessage(
        EventId = PaymentLogEvents.AttemptMismatch,
        Level = LogLevel.Warning,
        Message = "{Provider} transaction {TransactionId} for {Amount} does not match attempt {PaymentAttemptId} "
            + "of {AttemptProvider} for {AttemptAmount}.")]
    public static partial void AttemptMismatch(
        this ILogger logger,
        PaymentProvider provider,
        ProviderTransactionId transactionId,
        Money amount,
        Guid paymentAttemptId,
        PaymentProvider attemptProvider,
        Money attemptAmount);

    [LoggerMessage(
        EventId = PaymentLogEvents.ObligationMismatch,
        Level = LogLevel.Warning,
        Message = "{Provider} transaction {TransactionId} for {Amount} does not match the obligation of order {OrderId} "
            + "for {ObligationAmount}.")]
    public static partial void ObligationMismatch(
        this ILogger logger,
        PaymentProvider provider,
        ProviderTransactionId transactionId,
        Money amount,
        Guid orderId,
        Money obligationAmount);

    [LoggerMessage(
        EventId = PaymentLogEvents.LockTimeout,
        Level = LogLevel.Warning,
        Message = "The lock of order {OrderId} was not acquired for {Provider} transaction {TransactionId}.")]
    public static partial void LockTimeout(
        this ILogger logger,
        Guid orderId,
        PaymentProvider provider,
        ProviderTransactionId transactionId);
}
