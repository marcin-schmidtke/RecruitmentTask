using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Core.Payments.Transactions;

namespace PaymentSample.Core.Payments.Settlements.Persistence;

public interface IPaymentRepository
{
    /// <summary>
    /// Finds the payment identified by the provider and its transaction id.
    /// </summary>
    Task<RecordedPayment?> FindByTransactionAsync(
        PaymentProvider provider,
        ProviderTransactionId transactionId,
        ITransaction? transaction,
        CancellationToken cancellationToken);

    /// <summary>
    /// Lists the payments recorded for the order. An order has a few: one that settles it and an overpayment for each
    /// other attempt paid.
    /// </summary>
    Task<IReadOnlyList<RecordedPayment>> ListByOrderAsync(
        Guid orderId,
        ITransaction? transaction,
        CancellationToken cancellationToken);

    /// <summary>
    /// Adds the payment unless the provider and transaction id are already recorded. Does not throw for a duplicate.
    /// </summary>
    Task<PaymentRecordResult> TryAddAsync(
        RecordedPayment payment,
        ITransaction transaction,
        CancellationToken cancellationToken);
}
