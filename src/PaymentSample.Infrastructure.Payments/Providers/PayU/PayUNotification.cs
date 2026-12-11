namespace PaymentSample.Infrastructure.Payments.Providers.PayU;

/// <summary>
/// The fields of a PayU order status notification that the settlement needs; PayU sends more. Every field may be
/// missing, so the reader decides what a missing value means.
/// </summary>
public sealed record PayUNotification(PayUOrder? Order);

/// <param name="OrderId">PayU's id of the order: the transaction id of the payment.</param>
/// <param name="ExtOrderId">The shop's id sent when the order was created: the payment attempt id.</param>
/// <param name="TotalAmount">The amount in the smallest currency unit, as text, e.g. <c>"5000"</c> for 50.00 PLN.</param>
/// <param name="CurrencyCode">The ISO 4217 code, e.g. <c>PLN</c>.</param>
/// <param name="Status">The order status, e.g. <c>PENDING</c>, <c>COMPLETED</c> or <c>CANCELED</c>.</param>
public sealed record PayUOrder(
    string? OrderId,
    string? ExtOrderId,
    string? TotalAmount,
    string? CurrencyCode,
    string? Status);
