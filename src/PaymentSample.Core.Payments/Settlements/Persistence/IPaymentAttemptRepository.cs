using PaymentSample.Core.Payments.Settlements.ReadModels;
using PaymentSample.Core.Payments.Transactions;

namespace PaymentSample.Core.Payments.Settlements.Persistence;

public interface IPaymentAttemptRepository
{
    /// <summary>
    /// Finds the attempt with the given id, read together with the obligation of its order.
    /// </summary>
    Task<PaymentAttemptWithObligation?> FindWithObligationAsync(
        Guid paymentAttemptId,
        ITransaction? transaction,
        CancellationToken cancellationToken);
}
