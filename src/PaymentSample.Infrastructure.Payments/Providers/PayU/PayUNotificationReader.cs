using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.Infrastructure.Payments.Providers.PayU;

/// <summary>
/// The PayU notification reader: verifies the signature, the hash of the body followed by the second key of the point
/// of sale, and maps PayU's order onto a payment confirmation.
/// </summary>
public sealed class PayUNotificationReader : IPayUNotificationReader
{
    private const string CompletedStatus = "COMPLETED";

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The currencies of the settlement under the ISO 4217 codes PayU sends in <c>currencyCode</c>, compared exactly
    /// as sent. A currency PayU supports but the settlement does not is not in the map.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, Currency> Currencies =
        new Dictionary<string, Currency>(StringComparer.Ordinal) { ["PLN"] = Currency.PLN };

    private readonly string _secondKey;

    /// <param name="options">Validated when the application starts, see <see cref="PayUOptions.IsValid"/>.</param>
    public PayUNotificationReader(IOptions<PayUOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _secondKey = options.Value.SecondKey;
    }

    public PayUNotificationReadResult Read(ReadOnlySpan<byte> body, string? signatureHeader)
    {
        if (!PayUSignature.IsValid(body, signatureHeader, _secondKey))
        {
            return PayUNotificationReadResult.InvalidSignature(signatureHeader is not null, body.Length);
        }

        PayUOrder? order;
        try
        {
            order = JsonSerializer.Deserialize<PayUNotification>(body, SerializerOptions)?.Order;
        }
        catch (JsonException)
        {
            return PayUNotificationReadResult.Malformed("The body is not valid JSON.");
        }

        if (order is null || string.IsNullOrWhiteSpace(order.Status) || string.IsNullOrWhiteSpace(order.OrderId))
        {
            return PayUNotificationReadResult.Malformed("The notification has no order with an id and a status.");
        }

        // Only a completed order is a payment; PayU also reports e.g. PENDING and CANCELED.
        if (!string.Equals(order.Status, CompletedStatus, StringComparison.Ordinal))
        {
            return PayUNotificationReadResult.NotCompleted(order.OrderId, order.Status);
        }

        return ReadCompleted(order.OrderId, order);
    }

    /// <summary>
    /// A signed notification of a completed order whose data cannot be settled is final: PayU would send the same
    /// data again.
    /// </summary>
    private static PayUNotificationReadResult ReadCompleted(string orderId, PayUOrder order)
    {
        if (!ProviderTransactionId.IsValid(orderId))
        {
            return PayUNotificationReadResult.Unprocessable(orderId, "orderId is not a valid transaction id.");
        }

        if (!Guid.TryParse(order.ExtOrderId, out var paymentAttemptId) || paymentAttemptId == Guid.Empty)
        {
            return PayUNotificationReadResult.Unprocessable(orderId, "extOrderId is not a payment attempt id.");
        }

        if (!TryReadAmount(order.TotalAmount, out var amount))
        {
            return PayUNotificationReadResult.Unprocessable(orderId, "totalAmount is not a valid amount in minor units.");
        }

        if (order.CurrencyCode is null || !Currencies.TryGetValue(order.CurrencyCode, out var currency))
        {
            return PayUNotificationReadResult.Unprocessable(orderId, "currencyCode is not a supported currency.");
        }

        return PayUNotificationReadResult.Completed(new PaymentConfirmation(
            paymentAttemptId,
            PaymentProvider.PayU,
            ProviderTransactionId.Create(orderId),
            new Money(amount, currency)));
    }

    /// <summary>
    /// PayU sends the amount in minor units of the currency, e.g. <c>"5000"</c> for 50.00 PLN.
    /// </summary>
    private static bool TryReadAmount(string? totalAmount, out decimal amount)
    {
        amount = 0m;
        if (!long.TryParse(totalAmount, NumberStyles.None, CultureInfo.InvariantCulture, out var minorUnits))
        {
            return false;
        }

        amount = minorUnits / 100m;
        return PaymentAmountRules.IsValid(amount);
    }
}
