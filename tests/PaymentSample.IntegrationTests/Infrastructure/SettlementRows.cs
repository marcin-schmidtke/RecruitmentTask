using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.IntegrationTests.Infrastructure;

/// <summary>
/// Inserts an obligation and its attempts with identifiers of their own, so a test touches only its own rows.
/// </summary>
public sealed class SettlementRows(TestDatabaseFixture database)
{
    private readonly SettlementTestRepository _records = new(database);

    public static DateTime UtcTime { get; } = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    public Guid OrderId { get; } = Guid.NewGuid();

    public async Task<SettlementRows> WithObligationAsync(decimal amount = 50.00m, string currency = "PLN")
    {
        await _records.AddObligationAsync(OrderId, amount, currency);
        return this;
    }

    public async Task<PaymentAttempt> AddAttemptAsync(PaymentProvider? provider = null, decimal amount = 50.00m)
    {
        var attempt = new PaymentAttempt(
            Guid.NewGuid(),
            OrderId,
            provider ?? PaymentProvider.PayU,
            new Money(amount, Currency.PLN));

        await _records.AddAttemptAsync(attempt);
        return attempt;
    }

    public static RecordedPayment PaymentFor(
        PaymentAttempt attempt,
        PaymentOutcome outcome,
        string? transactionId = null) =>
        new(
            Guid.NewGuid(),
            attempt.PaymentAttemptId,
            attempt.OrderId,
            attempt.Provider,
            ProviderTransactionId.Create(transactionId ?? NewTransactionId()),
            attempt.Amount,
            outcome,
            UtcTime);

    public static string NewTransactionId() => $"TX-{Guid.NewGuid():N}";
}
