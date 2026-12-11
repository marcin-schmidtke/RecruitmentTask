namespace PaymentSample.Core.Payments.Transactions;

/// <summary>
/// Opens a local database transaction. Shared by the whole application like the locks in
/// <c>PaymentSample.Core.Payments.Locks</c>; it belongs in a shared project once more modules use it.
/// </summary>
public interface ITransactionManager
{
    /// <summary>
    /// Opens one connection and one READ COMMITTED transaction.
    /// </summary>
    Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken);
}
