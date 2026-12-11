using Dapper;
using PaymentSample.Core.Payments.Settlements.Messages;
using PaymentSample.Core.Payments.Settlements.Persistence;
using PaymentSample.Core.Payments.Transactions;
using PaymentSample.Infrastructure.Payments.Persistence.Outbox;
using PaymentSample.Infrastructure.Payments.Persistence.Transactions;

namespace PaymentSample.Infrastructure.Payments.Persistence.Repositories;

/// <summary>
/// Stores the envelope of a message in columns and the rest as the payload.
/// </summary>
public sealed class PostgresOutboxMessageRepository : IOutboxMessageRepository
{
    // The payload is sent as text and cast, because a text parameter is not implicitly converted to jsonb.
    private const string InsertSql = """
        INSERT INTO payment.outbox_messages (message_id, message_type, order_id, payload, created_datetime_utc)
        VALUES (@MessageId, @MessageType, @OrderId, CAST(@Payload AS jsonb), @CreatedDateTimeUtc)
        """;

    public async Task AddAsync(OutboxMessage message, ITransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        await using var scope = PostgresConnectionScope.InTransaction(transaction);

        var row = new OutboxMessageRow(
            message.MessageId,
            message.MessageType,
            message.OrderId,
            OutboxPayloads.Serialize(message),
            message.CreatedDateTimeUtc);
        await scope.Connection.ExecuteAsync(scope.Command(InsertSql, row, cancellationToken));
    }

    private sealed record OutboxMessageRow(
        Guid MessageId,
        string MessageType,
        Guid OrderId,
        string Payload,
        DateTime CreatedDateTimeUtc);
}
