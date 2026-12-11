namespace PaymentSample.Core.Payments.Locks;

/// <summary>
/// Serializes decisions about one order, e.g. whether a payment settles its obligation or is an overpayment.
/// </summary>
public sealed class OrderLockId : LockId
{
    private OrderLockId(Guid orderId)
        : base($"lock_order_{orderId:D}")
    {
        OrderId = orderId;
    }

    public Guid OrderId { get; }

    /// <exception cref="ArgumentException"><paramref name="orderId"/> is empty.</exception>
    public static OrderLockId Create(Guid orderId) => new(CommonTypesValidation.NotEmpty(orderId));
}
