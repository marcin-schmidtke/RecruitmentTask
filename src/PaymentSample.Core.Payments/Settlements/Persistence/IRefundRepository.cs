using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Core.Payments.Transactions;

namespace PaymentSample.Core.Payments.Settlements.Persistence;

public interface IRefundRepository
{
    Task AddAsync(Refund refund, ITransaction transaction, CancellationToken cancellationToken);
}
