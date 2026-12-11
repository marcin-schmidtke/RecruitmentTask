namespace PaymentSample.Core.Payments.Transactions;

/// <summary>
/// An open transaction, passed explicitly so every call that runs in it is visible in the code.
/// Reading repository methods take <c>ITransaction?</c>: with <see langword="null"/> the query runs on its own
/// connection, which is released right away. Writing methods and locks require a transaction: a write must be atomic
/// with the rest of the change, and a transaction-level lock would be released as soon as it was taken.
/// Disposing without <see cref="CommitAsync"/> rolls the transaction back and releases its connection and locks.
/// </summary>
public interface ITransaction : IAsyncDisposable
{
    /// <summary>
    /// Commits the transaction. It cannot be cancelled: once the work has reached the commit, finishing it is cheaper
    /// than doing it again, and a cancellation that arrives while the database commits would leave the caller unsure
    /// whether the changes were stored.
    /// </summary>
    Task CommitAsync();
}
