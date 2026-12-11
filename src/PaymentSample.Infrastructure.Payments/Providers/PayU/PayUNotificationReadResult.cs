using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.Infrastructure.Payments.Providers.PayU;

/// <summary>
/// The result of reading a notification. Created only by the factory methods: <see cref="Confirmation"/> is set if and
/// only if the kind is <see cref="PayUNotificationKind.Completed"/>, so a caller settles exactly the notifications that
/// carry a confirmation.
/// </summary>
public sealed record PayUNotificationReadResult
{
    private PayUNotificationReadResult(PayUNotificationKind kind)
    {
        Kind = kind;
    }

    public PayUNotificationKind Kind { get; }

    /// <summary>
    /// Whether the request had a signature header; set only for <see cref="PayUNotificationKind.InvalidSignature"/>.
    /// Only metadata of an unsigned request is kept: its body may come from anyone.
    /// </summary>
    public bool SignatureHeaderPresent { get; private init; }

    /// <summary>The length of the body in bytes; set only for <see cref="PayUNotificationKind.InvalidSignature"/>.</summary>
    public int BodyLength { get; private init; }

    /// <summary>PayU's order id, when the notification names one.</summary>
    public string? OrderId { get; private init; }

    /// <summary>PayU's order status; set only for <see cref="PayUNotificationKind.NotCompleted"/>.</summary>
    public string? Status { get; private init; }

    /// <summary>
    /// Why the notification cannot be settled, as one sentence; set only for <see cref="PayUNotificationKind.Malformed"/>
    /// and <see cref="PayUNotificationKind.Unprocessable"/>.
    /// </summary>
    public string? Reason { get; private init; }

    /// <summary>The payment to settle; set only for <see cref="PayUNotificationKind.Completed"/>.</summary>
    public PaymentConfirmation? Confirmation { get; private init; }

    public static PayUNotificationReadResult InvalidSignature(bool signatureHeaderPresent, int bodyLength) =>
        new(PayUNotificationKind.InvalidSignature)
        {
            SignatureHeaderPresent = signatureHeaderPresent,
            BodyLength = bodyLength,
        };

    public static PayUNotificationReadResult Malformed(string reason) =>
        new(PayUNotificationKind.Malformed) { Reason = reason };

    public static PayUNotificationReadResult NotCompleted(string orderId, string status) =>
        new(PayUNotificationKind.NotCompleted) { OrderId = orderId, Status = status };

    public static PayUNotificationReadResult Unprocessable(string orderId, string reason) =>
        new(PayUNotificationKind.Unprocessable) { OrderId = orderId, Reason = reason };

    public static PayUNotificationReadResult Completed(PaymentConfirmation confirmation)
    {
        ArgumentNullException.ThrowIfNull(confirmation);

        return new PayUNotificationReadResult(PayUNotificationKind.Completed)
        {
            OrderId = confirmation.TransactionId.Value,
            Confirmation = confirmation,
        };
    }
}
