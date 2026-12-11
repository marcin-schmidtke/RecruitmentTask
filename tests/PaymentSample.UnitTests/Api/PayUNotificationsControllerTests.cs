using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PaymentSample.Api.Payments.Controllers;
using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;
using PaymentSample.Core.Payments.Settlements.Results;
using PaymentSample.Core.Payments.Settlements.Services;
using PaymentSample.Infrastructure.Payments.Providers.PayU;

namespace PaymentSample.UnitTests.Api;

/// <summary>
/// The webhook's answer to each result of reading a notification, with the reader and the settlement replaced.
/// PayU repeats a notification until it gets <c>200</c>, so only a busy order lock gets another status.
/// </summary>
public sealed class PayUNotificationsControllerTests
{
    private const string Body = """{ "order": { "orderId": "PAYU-ORDER-1" } }""";
    private const string Signature = "sender=checkout;signature=00;algorithm=MD5;content=DOCUMENT";

    private static readonly PaymentConfirmation Confirmation = new(
        Guid.NewGuid(),
        PaymentProvider.PayU,
        ProviderTransactionId.Create("PAYU-ORDER-1"),
        new Money(50m, Currency.PLN));

    private readonly IPaymentSettlementService _settlementService = Substitute.For<IPaymentSettlementService>();
    private readonly RecordingLogger<PayUNotificationsController> _logger = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public static TheoryData<PayUNotificationKind> KindsWithoutConfirmation() =>
        new(Enum.GetValues<PayUNotificationKind>().Where(kind => kind != PayUNotificationKind.Completed));

    // Every kind but Completed, including one added later: the test fails until it has a result and a log event.
    [Theory]
    [MemberData(nameof(KindsWithoutConfirmation))]
    public async Task NotificationWithoutConfirmation_IsAcknowledgedAndLoggedWithoutSettlement(PayUNotificationKind kind)
    {
        var (result, eventName, level) = NotSettled(kind);

        var response = await ReceiveAsync(new FakeReader(result));

        Assert.IsType<OkResult>(response);
        Assert.Equal(level, _logger.Single(eventName).Level);
        await _settlementService.DidNotReceiveWithAnyArgs().SettleAsync(default!, CancellationToken);
    }

    [Fact]
    public async Task InvalidSignature_IsLoggedWithMetadataOnly()
    {
        await ReceiveAsync(new FakeReader(PayUNotificationReadResult.InvalidSignature(true, bodyLength: 42)));

        var message = _logger.Single("InvalidSignature").Message;
        Assert.Contains("signature header present: True", message, StringComparison.Ordinal);
        Assert.Contains("body length: 42 bytes", message, StringComparison.Ordinal);
        Assert.DoesNotContain("PAYU-ORDER-1", message, StringComparison.Ordinal);
    }

    public static TheoryData<PaymentSettlementStatus> FinalStatuses() =>
        new(Enum.GetValues<PaymentSettlementStatus>().Where(status => status != PaymentSettlementStatus.LockTimeout));

    // Every status but LockTimeout, including one added later: the test fails until the status has a result here and
    // a response in the controller.
    [Theory]
    [MemberData(nameof(FinalStatuses))]
    public async Task FinalSettlementResult_IsAcknowledged(PaymentSettlementStatus status)
    {
        ReturnSettlement(status);

        var response = await ReceiveAsync(new FakeReader(PayUNotificationReadResult.Completed(Confirmation)));

        Assert.IsType<OkResult>(response);
        await _settlementService.Received(1).SettleAsync(Confirmation, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LockTimeout_IsServiceUnavailableSoThatPayURepeatsTheNotification()
    {
        ReturnSettlement(PaymentSettlementStatus.LockTimeout);

        var response = await ReceiveAsync(new FakeReader(PayUNotificationReadResult.Completed(Confirmation)));

        var problem = Assert.IsType<ObjectResult>(response);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, problem.StatusCode);
        Assert.IsType<ProblemDetails>(problem.Value);
    }

    [Fact]
    public async Task ReaderGetsTheExactBodyAndTheSignatureHeader()
    {
        var reader = new FakeReader(PayUNotificationReadResult.InvalidSignature(false, bodyLength: 0));

        await ReceiveAsync(reader);

        Assert.Equal(Encoding.UTF8.GetBytes(Body), reader.Body);
        Assert.Equal(Signature, reader.SignatureHeader);
    }

    // The server reports a body over the request size limit with this exception while the body is read.
    [Fact]
    public async Task BodyOverTheSizeLimit_IsPayloadTooLargeAndLoggedWithoutReading()
    {
        var reader = new FakeReader(PayUNotificationReadResult.InvalidSignature(false, bodyLength: 0));

        var response = await ReceiveAsync(reader, new TooLargeBodyStream());

        var problem = Assert.IsType<ObjectResult>(response);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, problem.StatusCode);
        Assert.Equal(LogLevel.Warning, _logger.Single("BodyTooLarge").Level);
        Assert.Null(reader.Body);
        await _settlementService.DidNotReceiveWithAnyArgs().SettleAsync(default!, CancellationToken);
    }

    private static (PayUNotificationReadResult Result, string EventName, LogLevel Level) NotSettled(
        PayUNotificationKind kind) =>
        kind switch
        {
            PayUNotificationKind.InvalidSignature =>
                (PayUNotificationReadResult.InvalidSignature(false, bodyLength: 0), "InvalidSignature", LogLevel.Warning),
            PayUNotificationKind.Malformed =>
                (PayUNotificationReadResult.Malformed("No order."), "Malformed", LogLevel.Warning),
            PayUNotificationKind.NotCompleted =>
                (PayUNotificationReadResult.NotCompleted("PAYU-ORDER-1", "PENDING"), "NotCompleted", LogLevel.Information),
            PayUNotificationKind.Unprocessable =>
                (PayUNotificationReadResult.Unprocessable("PAYU-ORDER-1", "Bad amount."), "Unprocessable", LogLevel.Warning),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The test has no result for this kind."),
        };

    private void ReturnSettlement(PaymentSettlementStatus status) =>
        _settlementService
            .SettleAsync(default!, CancellationToken)
            .ReturnsForAnyArgs(status switch
            {
                PaymentSettlementStatus.Settled => PaymentSettlementResult.Settled(Guid.NewGuid(), replayed: false),
                PaymentSettlementStatus.Overpayment => PaymentSettlementResult.Overpayment(Guid.NewGuid(), replayed: false),
                PaymentSettlementStatus.Conflict => PaymentSettlementResult.Conflict(),
                PaymentSettlementStatus.AttemptNotFound => PaymentSettlementResult.AttemptNotFound(),
                PaymentSettlementStatus.Mismatch => PaymentSettlementResult.Mismatch(),
                PaymentSettlementStatus.LockTimeout => PaymentSettlementResult.LockTimeout(),
                _ => throw new ArgumentOutOfRangeException(nameof(status), status, "The test has no result for this status."),
            });

    private Task<IActionResult> ReceiveAsync(IPayUNotificationReader reader, Stream? body = null)
    {
        var httpContext = new DefaultHttpContext
        {
            // Problem() takes the problem details factory from the request services.
            RequestServices = new ServiceCollection().AddControllers().Services.BuildServiceProvider(),
        };
        httpContext.Request.Body = body ?? new MemoryStream(Encoding.UTF8.GetBytes(Body));

        var controller = new PayUNotificationsController(reader, _settlementService, _logger)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
        };

        return controller.ReceiveAsync(Signature, CancellationToken);
    }

    /// <summary>
    /// A hand-written reader: a <see cref="ReadOnlySpan{T}"/> argument cannot be recorded by a mocking library.
    /// </summary>
    private sealed class FakeReader(PayUNotificationReadResult result) : IPayUNotificationReader
    {
        public byte[]? Body { get; private set; }

        public string? SignatureHeader { get; private set; }

        public PayUNotificationReadResult Read(ReadOnlySpan<byte> body, string? signatureHeader)
        {
            Body = body.ToArray();
            SignatureHeader = signatureHeader;
            return result;
        }
    }

    /// <summary>A request body over the limit, as the server reports it on the first read.</summary>
    private sealed class TooLargeBodyStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw TooLarge();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw TooLarge();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private static BadHttpRequestException TooLarge() =>
            new("Request body too large.", StatusCodes.Status413PayloadTooLarge);
    }
}
