namespace PaymentSample.Api.Payments.Controllers;

/// <summary>
/// Log events of <see cref="PayUNotificationsController"/> for notifications that are acknowledged without a
/// settlement; a settled notification is logged by the settlement. A warning marks a case that needs a person's
/// attention.
/// </summary>
internal static partial class PayUNotificationLog
{
    // From 101–199, the range of provider notifications in PaymentLogEvents.
    private const int InvalidSignatureEvent = 101;
    private const int MalformedEvent = 102;
    private const int NotCompletedEvent = 103;
    private const int UnprocessableEvent = 104;
    private const int BodyTooLargeEvent = 105;

    [LoggerMessage(
        EventId = InvalidSignatureEvent,
        Level = LogLevel.Warning,
        Message = "A PayU notification has no valid signature (signature header present: {SignatureHeaderPresent}, "
            + "body length: {BodyLength} bytes).")]
    public static partial void InvalidSignature(this ILogger logger, bool signatureHeaderPresent, int bodyLength);

    [LoggerMessage(
        EventId = MalformedEvent,
        Level = LogLevel.Warning,
        Message = "A signed PayU notification is malformed: {Reason}")]
    public static partial void Malformed(this ILogger logger, string? reason);

    [LoggerMessage(
        EventId = NotCompletedEvent,
        Level = LogLevel.Information,
        Message = "PayU order {OrderId} is {Status}; nothing to settle.")]
    public static partial void NotCompleted(this ILogger logger, string? orderId, string? status);

    [LoggerMessage(
        EventId = UnprocessableEvent,
        Level = LogLevel.Warning,
        Message = "Completed PayU order {OrderId} cannot be settled: {Reason}")]
    public static partial void Unprocessable(this ILogger logger, string? orderId, string? reason);

    [LoggerMessage(
        EventId = BodyTooLargeEvent,
        Level = LogLevel.Warning,
        Message = "A request to the PayU webhook has a body larger than {MaxBodyBytes} bytes; it is not read.")]
    public static partial void BodyTooLarge(this ILogger logger, int maxBodyBytes);
}
