using System.Text;
using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Infrastructure.Payments.Providers.PayU;

namespace PaymentSample.IntegrationTests.Infrastructure;

/// <summary>
/// Builds PayU order notifications as raw JSON, signs them with the test second key, and sends them to the webhook.
/// </summary>
public static class PayUNotifications
{
    public const string Path = "/payments/payu/notifications";
    public const string SecondKey = "integration-test-second-key";

    public static string Json(
        PaymentAttempt attempt,
        string payUOrderId,
        string totalAmount = "5000",
        string currencyCode = "PLN",
        string status = "COMPLETED",
        string? extOrderId = null) =>
        $$"""
        {
          "order": {
            "orderId": "{{payUOrderId}}",
            "extOrderId": "{{extOrderId ?? attempt.PaymentAttemptId.ToString("D")}}",
            "orderCreateDate": "2026-12-10T12:00:00.000+01:00",
            "customerIp": "127.0.0.1",
            "merchantPosId": "300746",
            "description": "Order",
            "currencyCode": "{{currencyCode}}",
            "totalAmount": "{{totalAmount}}",
            "status": "{{status}}"
          },
          "localReceiptDateTime": "2026-12-10T12:00:05.000+01:00"
        }
        """;

    /// <summary>
    /// Adds a field PayU does not define, so the body of <paramref name="notification"/> has exactly
    /// <paramref name="bytes"/> bytes.
    /// </summary>
    public static string PaddedTo(string notification, int bytes)
    {
        const string emptyPadding = "\"padding\":\"\",";
        var padding = bytes - Encoding.UTF8.GetByteCount(notification) - emptyPadding.Length;
        ArgumentOutOfRangeException.ThrowIfNegative(padding, nameof(bytes));

        return notification.Insert(1, $"\"padding\":\"{new string('x', padding)}\",");
    }

    public static string SignatureHeader(string body, string secondKey = SecondKey, string algorithm = "MD5")
    {
        var hash = PayUSignature.Hash(algorithm, Encoding.UTF8.GetBytes(body), secondKey)!;
        return $"sender=checkout;signature={Convert.ToHexStringLower(hash)};algorithm={algorithm};content=DOCUMENT";
    }

    /// <summary>Sends <paramref name="body"/> signed with the test key, or with <paramref name="signature"/> when given.</summary>
    public static async Task<HttpResponseMessage> NotifyAsync(this HttpClient client, string body, string? signature = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Path)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation(PayUSignature.HeaderName, signature ?? SignatureHeader(body));

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static string NewPayUOrderId() => $"PAYU{Guid.NewGuid():N}".ToUpperInvariant();
}
