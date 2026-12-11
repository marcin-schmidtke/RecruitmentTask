using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PaymentSample.Core.Payments.Settlements.Messages;
using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Core.Payments.Settlements.Persistence;
using PaymentSample.Core.Payments.Transactions;
using PaymentSample.Infrastructure.Payments.Persistence.Repositories;

namespace PaymentSample.IntegrationTests.Infrastructure;

/// <summary>A write of the settlement that a test can make fail.</summary>
public enum SettlementWrite
{
    PaymentSettled,
    Refund,
    ExecuteRefund,
}

/// <summary>
/// Makes the first call of one settlement write throw and passes every other call to the PostgreSQL repositories,
/// so a retry on the same host succeeds. The failure happens inside the settlement transaction, like a lost
/// connection or a rejected statement would.
/// </summary>
public sealed class OneTimeWriteFailure(SettlementWrite write)
{
    public const string Message = "Simulated one-time write failure.";

    private int _failed;

    /// <summary>Replaces the refund and outbox repositories of the host with ones that fail <paramref name="write"/> once.</summary>
    public static void Inject(IServiceCollection services, SettlementWrite write)
    {
        var failure = new OneTimeWriteFailure(write);
        services.Replace(ServiceDescriptor.Singleton<IRefundRepository>(_ => new RefundRepository(
            new PostgresRefundRepository(), failure)));
        services.Replace(ServiceDescriptor.Singleton<IOutboxMessageRepository>(_ => new OutboxMessageRepository(
            new PostgresOutboxMessageRepository(), failure)));
    }

    private void ThrowOnFirst(SettlementWrite attempted)
    {
        if (attempted == write && Interlocked.Exchange(ref _failed, 1) == 0)
        {
            throw new InvalidOperationException(Message);
        }
    }

    private sealed class RefundRepository(IRefundRepository inner, OneTimeWriteFailure failure) : IRefundRepository
    {
        public async Task AddAsync(Refund refund, ITransaction transaction, CancellationToken cancellationToken)
        {
            failure.ThrowOnFirst(SettlementWrite.Refund);
            await inner.AddAsync(refund, transaction, cancellationToken);
        }
    }

    private sealed class OutboxMessageRepository(IOutboxMessageRepository inner, OneTimeWriteFailure failure)
        : IOutboxMessageRepository
    {
        public async Task AddAsync(OutboxMessage message, ITransaction transaction, CancellationToken cancellationToken)
        {
            failure.ThrowOnFirst(message switch
            {
                PaymentSettled => SettlementWrite.PaymentSettled,
                ExecuteRefund => SettlementWrite.ExecuteRefund,
                _ => throw new ArgumentOutOfRangeException(nameof(message), message.GetType().Name, null),
            });
            await inner.AddAsync(message, transaction, cancellationToken);
        }
    }
}
