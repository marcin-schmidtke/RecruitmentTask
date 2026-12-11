namespace PaymentSample.Core.Payments.Settlements.Messages;

/// <summary>
/// A message recorded in the outbox in the same transaction as the change it reports. The base holds the envelope
/// every message has: its id, the order whose messages are handled in creation order, and the creation time. A message
/// type adds only the fields its receiver needs. A new type is a new subclass; the outbox needs no change.
/// Properties have no setters, so a copy made with <c>with</c> cannot break the rules checked on creation.
/// </summary>
public abstract record OutboxMessage
{
    /// <exception cref="ArgumentException">The message id or the order id is empty, or the time is not UTC.</exception>
    protected OutboxMessage(Guid messageId, Guid orderId, DateTime createdDateTimeUtc)
    {
        MessageId = CommonTypesValidation.NotEmpty(messageId);
        OrderId = CommonTypesValidation.NotEmpty(orderId);
        CreatedDateTimeUtc = CommonTypesValidation.Utc(createdDateTimeUtc);
    }

    /// <summary>
    /// The name under which the receiver recognizes the message. Part of the contract with the receiver, so it is
    /// declared by each type and does not follow a rename of the class.
    /// </summary>
    public abstract string MessageType { get; }

    public Guid MessageId { get; }

    public Guid OrderId { get; }

    public DateTime CreatedDateTimeUtc { get; }
}
