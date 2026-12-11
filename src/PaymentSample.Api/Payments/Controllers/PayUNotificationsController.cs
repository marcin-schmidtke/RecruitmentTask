using System.Diagnostics;
using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using PaymentSample.Api.OpenApi;
using PaymentSample.Core.Payments.Settlements.Results;
using PaymentSample.Core.Payments.Settlements.Services;
using PaymentSample.Infrastructure.Payments.Providers.PayU;

namespace PaymentSample.Api.Payments.Controllers;

/// <summary>
/// The PayU webhook: order status notifications sent by PayU.
/// </summary>
[ApiController]
[Route("payments/payu/notifications")]
public sealed class PayUNotificationsController(
    IPayUNotificationReader reader,
    IPaymentSettlementService settlementService,
    ILogger<PayUNotificationsController> logger) : ControllerBase
{
    /// <summary>
    /// The largest body read. A PayU notification takes a few kilobytes even with many products; the webhook takes no
    /// credentials, so the limit keeps anyone from making it buffer and hash large bodies.
    /// </summary>
    public const int MaxBodyBytes = 64 * 1024;

    /// <summary>
    /// Receives a PayU order status notification and settles a completed order.
    /// </summary>
    /// <remarks>
    /// The body is PayU's notification and the <c>OpenPayu-Signature</c> header its signature: the hash of the exact
    /// body followed by the second key of the point of sale. A completed order is recorded as the payment that settles
    /// the order's obligation, or as an overpayment with a pending refund when the obligation is already settled.
    ///
    /// PayU repeats a notification until it gets <c>200</c>. For a notification it sends, another status is returned
    /// only for a cause that passes without a deployment: a busy order lock (<c>503</c>) or an unexpected error
    /// (<c>500</c>); nothing is recorded then. Every other notification is acknowledged with <c>200</c>: a recorded or
    /// repeated payment, an order that is not completed, a payment that cannot be settled, a missing or invalid
    /// signature, and a body that is not a notification. The last three are logged as warnings for a person to resolve;
    /// a payment they leave unsettled is settled by the synchronization of payment statuses, which queries PayU. The
    /// content type is not checked: the signature covers the bytes, whatever the header says. A body larger than
    /// 64 KiB is rejected with <c>413</c>: PayU never sends one.
    /// </remarks>
    [HttpPost]
    [DisableFormValueBinding]
    [RequestSizeLimit(MaxBodyBytes)]
    [EndpointName("ReceivePayUNotification")]
    [RawRequestBody(typeof(PayUNotification), MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status200OK, Description = "The notification is handled; PayU stops repeating it.")]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status413PayloadTooLarge,
        MediaTypeNames.Application.ProblemJson,
        Description = "The body is larger than 64 KiB, so it is not a PayU notification; nothing is recorded.")]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status500InternalServerError,
        MediaTypeNames.Application.ProblemJson,
        Description = "An unexpected error, e.g. a failed write. The transaction is rolled back; PayU repeats it.")]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status503ServiceUnavailable,
        MediaTypeNames.Application.ProblemJson,
        Description = "Another notification of the same order held its lock too long; PayU repeats the notification.")]
    public async Task<IActionResult> ReceiveAsync(
        [FromHeader(Name = PayUSignature.HeaderName)] string? signature,
        CancellationToken cancellationToken)
    {
        if (await TryReadBodyAsync(cancellationToken) is not { } body)
        {
            logger.BodyTooLarge(MaxBodyBytes);
            return Problem(
                statusCode: StatusCodes.Status413PayloadTooLarge,
                title: "Body too large",
                detail: $"A PayU notification has at most {MaxBodyBytes} bytes.");
        }

        var notification = reader.Read(body, signature);
        if (notification.Confirmation is not { } confirmation)
        {
            // Acknowledged so that PayU stops repeating it: a repeat carries the same data and cannot be settled either.
            LogNotSettled(notification);
            return Ok();
        }

        var result = await settlementService.SettleAsync(confirmation, cancellationToken);
        return ToResponse(result.Status);
    }

    /// <summary>
    /// Every status is mapped explicitly: a new one fails with <c>500</c>, which PayU repeats, instead of being
    /// acknowledged by default and never repeated.
    /// </summary>
    private IActionResult ToResponse(PaymentSettlementStatus status) =>
        status switch
        {
            // Final results, already logged by the settlement.
            PaymentSettlementStatus.Settled
                or PaymentSettlementStatus.Overpayment
                or PaymentSettlementStatus.Conflict
                or PaymentSettlementStatus.AttemptNotFound
                or PaymentSettlementStatus.Mismatch => Ok(),
            PaymentSettlementStatus.LockTimeout => Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Order busy",
                detail: "Another notification of the same order is being settled."),
            _ => throw new UnreachableException($"Settlement status {status} has no response."),
        };

    /// <summary>
    /// The signature covers the exact bytes of the body, so the body is read as sent, not through model binding.
    /// The server enforces <see cref="MaxBodyBytes"/> while the body is read and reports a larger one with an
    /// exception; caught here, it gets <c>413</c> instead of becoming an unexpected error.
    /// </summary>
    /// <returns>The body; <see langword="null"/> when it is larger than <see cref="MaxBodyBytes"/>.</returns>
    private async Task<byte[]?> TryReadBodyAsync(CancellationToken cancellationToken)
    {
        using var body = new MemoryStream();
        try
        {
            await Request.Body.CopyToAsync(body, cancellationToken);
        }
        catch (BadHttpRequestException exception)
            when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return null;
        }

        return body.ToArray();
    }

    private void LogNotSettled(PayUNotificationReadResult notification)
    {
        switch (notification.Kind)
        {
            case PayUNotificationKind.InvalidSignature:
                logger.InvalidSignature(notification.SignatureHeaderPresent, notification.BodyLength);
                break;
            case PayUNotificationKind.Malformed:
                logger.Malformed(notification.Reason);
                break;
            case PayUNotificationKind.NotCompleted:
                logger.NotCompleted(notification.OrderId, notification.Status);
                break;
            case PayUNotificationKind.Unprocessable:
                logger.Unprocessable(notification.OrderId, notification.Reason);
                break;
            default:
                throw new UnreachableException($"A {notification.Kind} notification has no confirmation to settle.");
        }
    }
}
