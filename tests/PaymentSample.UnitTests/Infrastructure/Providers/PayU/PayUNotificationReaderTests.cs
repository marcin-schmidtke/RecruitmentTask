using System.Text;
using Microsoft.Extensions.Options;
using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Infrastructure.Payments.Providers.PayU;

namespace PaymentSample.UnitTests.Infrastructure.Providers.PayU;

public sealed class PayUNotificationReaderTests
{
    private const string SecondKey = "unit-test-second-key";
    private const string PaymentAttemptId = "33333333-3333-4333-8333-333333333301";

    private readonly PayUNotificationReader _reader = new(Options.Create(new PayUOptions { SecondKey = SecondKey }));

    [Fact]
    public void CompletedOrder_IsTranslatedIntoThePayment()
    {
        var result = ReadSigned(Notification());

        Assert.Equal(PayUNotificationKind.Completed, result.Kind);
        var confirmation = Assert.IsType<PaymentConfirmation>(result.Confirmation);
        Assert.Equal(Guid.Parse(PaymentAttemptId), confirmation.PaymentAttemptId);
        Assert.Same(PaymentProvider.PayU, confirmation.Provider);
        Assert.Equal("PAYU-ORDER-1", confirmation.TransactionId.Value);
        Assert.Equal(new Money(50.00m, Currency.PLN), confirmation.Amount);
    }

    [Fact]
    public void AmountInGrosze_IsConvertedExactly()
    {
        var result = ReadSigned(Notification(totalAmount: "1"));

        Assert.Equal(0.01m, result.Confirmation?.Amount.Value);
    }

    [Fact]
    public void UnsignedNotification_IsInvalidSignatureBeforeTheBodyIsRead()
    {
        var result = _reader.Read(Encoding.UTF8.GetBytes("not json"), signatureHeader: null);

        Assert.Equal(PayUNotificationKind.InvalidSignature, result.Kind);
        Assert.False(result.SignatureHeaderPresent);
        Assert.Equal(8, result.BodyLength);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{ "order": null }""")]
    [InlineData("""{ "order": { "orderId": "PAYU-ORDER-1" } }""")]
    [InlineData("""{ "order": { "status": "COMPLETED" } }""")]
    public void SignedBodyWithoutAnOrderIdAndStatus_IsMalformed(string body)
    {
        Assert.Equal(PayUNotificationKind.Malformed, ReadSigned(body).Kind);
    }

    [Theory]
    [InlineData("PENDING")]
    [InlineData("CANCELED")]
    [InlineData("completed")]
    public void StatusOtherThanCompleted_IsNotCompleted(string status)
    {
        var result = ReadSigned(Notification(status: status));

        Assert.Equal((PayUNotificationKind.NotCompleted, "PAYU-ORDER-1", status), (result.Kind, result.OrderId, result.Status));
    }

    [Theory]
    [InlineData("50.00", "PLN", PaymentAttemptId)]
    [InlineData("-5000", "PLN", PaymentAttemptId)]
    [InlineData("0", "PLN", PaymentAttemptId)]
    [InlineData("", "PLN", PaymentAttemptId)]
    [InlineData("5000", "EUR", PaymentAttemptId)]
    [InlineData("5000", "pln", PaymentAttemptId)]
    [InlineData("5000", " PLN", PaymentAttemptId)]
    [InlineData("5000", "", PaymentAttemptId)]
    [InlineData("5000", "PLN", "ORDER-123")]
    [InlineData("5000", "PLN", "00000000-0000-0000-0000-000000000000")]
    public void CompletedOrderWithDataThatCannotBeSettled_IsUnprocessable(
        string totalAmount,
        string currencyCode,
        string extOrderId)
    {
        var result = ReadSigned(Notification(totalAmount, currencyCode, extOrderId));

        Assert.Equal(PayUNotificationKind.Unprocessable, result.Kind);
        Assert.Equal("PAYU-ORDER-1", result.OrderId);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
        Assert.Null(result.Confirmation);
    }

    // A blank orderId is malformed; one padded with whitespace names an order, but not a valid transaction id.
    [Theory]
    [InlineData(" PAYU-ORDER-1")]
    [InlineData("PAYU-ORDER-1 ")]
    public void CompletedOrderWithAPaddedOrderId_IsUnprocessable(string orderId)
    {
        var result = ReadSigned(Notification(orderId: orderId));

        Assert.Equal((PayUNotificationKind.Unprocessable, orderId), (result.Kind, result.OrderId));
        Assert.Null(result.Confirmation);
    }

    private PayUNotificationReadResult ReadSigned(string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        var signature = Convert.ToHexStringLower(PayUSignature.Hash("MD5", bytes, SecondKey)!);

        return _reader.Read(bytes, $"sender=checkout;signature={signature};algorithm=MD5;content=DOCUMENT");
    }

    private static string Notification(
        string totalAmount = "5000",
        string currencyCode = "PLN",
        string extOrderId = PaymentAttemptId,
        string status = "COMPLETED",
        string orderId = "PAYU-ORDER-1") =>
        $$"""
        {
          "order": {
            "orderId": "{{orderId}}",
            "extOrderId": "{{extOrderId}}",
            "currencyCode": "{{currencyCode}}",
            "totalAmount": "{{totalAmount}}",
            "status": "{{status}}"
          }
        }
        """;
}
