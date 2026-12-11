using Dapper;
using Npgsql;
using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Core.Payments.Settlements.Persistence;
using PaymentSample.Core.Payments.Settlements.ReadModels;
using PaymentSample.Core.Payments.Transactions;
using PaymentSample.Infrastructure.Payments.Persistence.Transactions;

namespace PaymentSample.Infrastructure.Payments.Persistence.Repositories;

/// <summary>
/// Reads without row locks: decisions about an order are serialized by the order's advisory lock.
/// </summary>
public sealed class PostgresPaymentAttemptRepository(NpgsqlDataSource dataSource) : IPaymentAttemptRepository
{
    private const string FindWithObligationSql = """
        SELECT a.payment_attempt_id AS PaymentAttemptId, a.order_id AS OrderId, a.provider AS Provider,
               a.amount AS Amount, a.currency AS Currency,
               o.amount AS ObligationAmount, o.currency AS ObligationCurrency
        FROM payment.payment_attempts a
        JOIN payment.payment_obligations o ON o.order_id = a.order_id
        WHERE a.payment_attempt_id = @PaymentAttemptId
        """;

    public async Task<PaymentAttemptWithObligation?> FindWithObligationAsync(
        Guid paymentAttemptId,
        ITransaction? transaction,
        CancellationToken cancellationToken)
    {
        await using var scope = await PostgresConnectionScope.OpenAsync(dataSource, transaction, cancellationToken);
        var row = await scope.Connection.QuerySingleOrDefaultAsync<AttemptWithObligationRow>(
            scope.Command(
                FindWithObligationSql,
                new { PaymentAttemptId = paymentAttemptId },
                cancellationToken));

        return row?.ToDomain();
    }

    private sealed record AttemptWithObligationRow(
        Guid PaymentAttemptId,
        Guid OrderId,
        short Provider,
        decimal Amount,
        short Currency,
        decimal ObligationAmount,
        short ObligationCurrency)
    {
        public PaymentAttemptWithObligation ToDomain() =>
            new(
                new PaymentAttempt(
                    PaymentAttemptId,
                    OrderId,
                    PaymentProvider.FromCode(Provider),
                    new Money(Amount, Core.Payments.Currency.FromCode(Currency))),
                new PaymentObligation(
                    OrderId,
                    new Money(ObligationAmount, Core.Payments.Currency.FromCode(ObligationCurrency))));
    }
}
