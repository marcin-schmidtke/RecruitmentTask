using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Core.Payments.Settlements.Results;

namespace PaymentSample.Core.Payments.Settlements.Services;

/// <summary>
/// Settles one payment that the caller has already verified with the provider, e.g. a signed webhook notification or
/// the answer to a status query. Records a new payment as settling the order's obligation or as an overpayment
/// with a pending refund, or returns the result recorded earlier for the same provider and transaction id.
/// </summary>
public interface IPaymentSettlementService
{
    /// <exception cref="ArgumentNullException"><paramref name="confirmation"/> is <see langword="null"/>.</exception>
    Task<PaymentSettlementResult> SettleAsync(PaymentConfirmation confirmation, CancellationToken cancellationToken);
}
