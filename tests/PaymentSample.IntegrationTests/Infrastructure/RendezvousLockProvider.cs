using PaymentSample.Core.Payments.Locks;
using PaymentSample.Core.Payments.Transactions;

namespace PaymentSample.IntegrationTests.Infrastructure;

/// <summary>
/// Takes the lock through the real provider, then holds every caller until <paramref name="participants"/> callers have
/// their locks. Requests for different orders then all pass the checks before the lock, and none of them has recorded
/// a payment yet, so the race between them is certain instead of depending on timing.
/// </summary>
public sealed class RendezvousLockProvider(IDbLockProvider inner, int participants) : IDbLockProvider
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    private readonly TaskCompletionSource _allArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _arrived;

    public bool AllArrived => _allArrived.Task.IsCompletedSuccessfully;

    public async Task<DbLockResult> AcquireAsync(
        LockId lockId,
        ITransaction transaction,
        CancellationToken cancellationToken)
    {
        var result = await inner.AcquireAsync(lockId, transaction, cancellationToken);
        if (Interlocked.Increment(ref _arrived) == participants)
        {
            _allArrived.SetResult();
        }

        await _allArrived.Task.WaitAsync(WaitLimit, cancellationToken);
        return result;
    }
}
