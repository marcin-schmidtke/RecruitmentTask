using PaymentSample.Core.Payments.Settlements.Messages;
using PaymentSample.Core.Payments.Transactions;

namespace PaymentSample.Core.Payments.Settlements.Persistence;

public interface IOutboxMessageRepository
{
    /// <summary>
    /// Adds the message in the transaction of the change it reports, so it is stored if and only if that change is.
    /// </summary>
    Task AddAsync(OutboxMessage message, ITransaction transaction, CancellationToken cancellationToken);
}
