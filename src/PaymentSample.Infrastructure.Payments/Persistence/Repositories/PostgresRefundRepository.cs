using Dapper;
using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Core.Payments.Settlements.Persistence;
using PaymentSample.Core.Payments.Transactions;
using PaymentSample.Infrastructure.Payments.Persistence.Transactions;

namespace PaymentSample.Infrastructure.Payments.Persistence.Repositories;

public sealed class PostgresRefundRepository : IRefundRepository
{
    private const string InsertSql = """
        INSERT INTO payment.refunds (refund_id, payment_id, amount, currency, status, created_datetime_utc)
        VALUES (@RefundId, @PaymentId, @Amount, @Currency, @Status, @CreatedDateTimeUtc)
        """;

    public async Task AddAsync(Refund refund, ITransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(refund);
        await using var scope = PostgresConnectionScope.InTransaction(transaction);

        await scope.Connection.ExecuteAsync(scope.Command(InsertSql, RefundRow.From(refund), cancellationToken));
    }

    private sealed record RefundRow(
        Guid RefundId,
        Guid PaymentId,
        decimal Amount,
        short Currency,
        short Status,
        DateTime CreatedDateTimeUtc)
    {
        public static RefundRow From(Refund refund) =>
            new(
                refund.RefundId,
                refund.PaymentId,
                refund.Amount.Value,
                refund.Amount.Currency.Code,
                refund.Status.Code,
                refund.CreatedDateTimeUtc);
    }
}
