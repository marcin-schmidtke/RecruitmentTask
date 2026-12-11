using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using PaymentSample.Api.Payments.Controllers;
using PaymentSample.Core.Payments.Locks;
using PaymentSample.Core.Payments.Settlements.Messages;
using PaymentSample.Core.Payments.Settlements.Persistence;
using PaymentSample.Core.Payments.Transactions;
using PaymentSample.Infrastructure.Payments.Persistence.Locks;
using PaymentSample.Infrastructure.Payments.Providers.PayU;
using PaymentSample.IntegrationTests.Infrastructure;

namespace PaymentSample.IntegrationTests.Api;

/// <summary>
/// <c>POST /payments/payu/notifications</c> on the real host and PostgreSQL. PayU repeats a notification until it gets
/// <c>200</c>, so only a cause that passes without a deployment gets another status; everything else is a <c>200</c>.
/// Each test uses an order of its own and checks the database through a new connection.
/// </summary>
public sealed class PayUNotificationsApiTests(TestDatabaseFixture database) : IAsyncDisposable
{
    private readonly PaymentApiFactory _api = new(database);
    private readonly SettlementTestRepository _records = new(database);

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private HttpClient Client => _api.CreateClient();

    [Fact]
    public async Task CompletedOrder_SettlesTheObligation()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();

        var response = await Client.NotifyAsync(PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new OrderRecords(1, 1, 1, 0, 0), await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    [Fact]
    public async Task RepeatedNotification_IsAcknowledgedAndRecordedOnce()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();
        var notification = PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId());
        await Client.NotifyAsync(notification);

        var repeated = await Client.NotifyAsync(notification);

        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        Assert.Equal(new OrderRecords(1, 1, 1, 0, 0), await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    [Fact]
    public async Task SecondCompletedOrderOfASettledObligation_IsAnOverpaymentWithARefund()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var firstAttempt = await rows.AddAttemptAsync();
        var secondAttempt = await rows.AddAttemptAsync();
        await Client.NotifyAsync(PayUNotifications.Json(firstAttempt, PayUNotifications.NewPayUOrderId()));

        var response = await Client.NotifyAsync(
            PayUNotifications.Json(secondAttempt, PayUNotifications.NewPayUOrderId()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new OrderRecords(2, 1, 1, 1, 1), await _records.CountOrderRecordsAsync(rows.OrderId));
        await AssertPendingFullRefundOfTheOverpaymentAsync(rows.OrderId);
    }

    public static TheoryData<string> InvalidSignatures() => new()
    {
        "",
        "sender=checkout;algorithm=MD5;content=DOCUMENT",
        "sender=checkout;signature=not-hex;algorithm=MD5;content=DOCUMENT",
        "sender=checkout;signature=00112233445566778899aabbccddeeff;algorithm=CRC32;content=DOCUMENT",
    };

    [Theory]
    [MemberData(nameof(InvalidSignatures))]
    public async Task MalformedSignature_IsAcknowledgedAndRecordsNothing(string signature)
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();

        var response = await Client.NotifyAsync(
            PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId()),
            signature);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OrderRecords.Nothing, await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    [Fact]
    public async Task SignatureOfAnotherKeyOrBody_IsAcknowledgedAndRecordsNothing()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();
        var signed = PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId());
        var changed = signed.Replace("\"5000\"", "\"1\"", StringComparison.Ordinal);

        var otherKey = await Client.NotifyAsync(signed, PayUNotifications.SignatureHeader(signed, "another-key"));
        var otherBody = await Client.NotifyAsync(changed, PayUNotifications.SignatureHeader(signed));

        Assert.Equal(HttpStatusCode.OK, otherKey.StatusCode);
        Assert.Equal(HttpStatusCode.OK, otherBody.StatusCode);
        Assert.Equal(OrderRecords.Nothing, await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    [Fact]
    public async Task Sha256Signature_IsAccepted()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();
        var notification = PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId());

        var response = await Client.NotifyAsync(
            notification,
            PayUNotifications.SignatureHeader(notification, algorithm: "SHA-256"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new OrderRecords(1, 1, 1, 0, 0), await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    // The signature covers the bytes whatever the content type says, so the header neither rejects nor settles.
    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/x-www-form-urlencoded")]
    [InlineData("multipart/form-data")]
    [InlineData(null)]
    public async Task SignedNotificationWithAnotherOrNoContentType_IsSettled(string? contentType)
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();
        var body = PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId());
        using var request = new HttpRequestMessage(HttpMethod.Post, PayUNotifications.Path)
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)),
        };
        request.Content.Headers.ContentType = contentType is null ? null : new MediaTypeHeaderValue(contentType);
        request.Headers.TryAddWithoutValidation(PayUSignature.HeaderName, PayUNotifications.SignatureHeader(body));

        var response = await Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new OrderRecords(1, 1, 1, 0, 0), await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{ "order": { "status": "COMPLETED" } }""")]
    public async Task SignedBodyThatIsNotANotification_IsAcknowledged(string body)
    {
        var response = await Client.NotifyAsync(body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("PENDING")]
    [InlineData("WAITING_FOR_CONFIRMATION")]
    [InlineData("CANCELED")]
    public async Task OrderThatIsNotCompleted_IsAcknowledgedAndRecordsNothing(string status)
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();

        var response = await Client.NotifyAsync(
            PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId(), status: status));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OrderRecords.Nothing, await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    public static TheoryData<string, string, string?> UnsettleableOrders() => new()
    {
        // total amount, currency code, ext order id
        { "4999", "PLN", null },
        { "5000", "EUR", null },
        { "50.00", "PLN", null },
        { "5000", "PLN", "not-an-attempt-reference" },
        { "5000", "PLN", "33333333-3333-4333-8333-000000000000" },
    };

    // A repeat would carry the same data, so a final rejection is acknowledged and left to a person.
    [Theory]
    [MemberData(nameof(UnsettleableOrders))]
    public async Task CompletedOrderThatCannotBeSettled_IsAcknowledgedAndRecordsNothing(
        string totalAmount,
        string currencyCode,
        string? extOrderId)
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();

        var response = await Client.NotifyAsync(PayUNotifications.Json(
            attempt, PayUNotifications.NewPayUOrderId(), totalAmount, currencyCode, extOrderId: extOrderId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OrderRecords.Nothing, await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    [Fact]
    public async Task SamePayUOrderWithAnotherAmount_IsAcknowledgedAndKeepsTheRecordedPayment()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();
        var payUOrderId = PayUNotifications.NewPayUOrderId();
        await Client.NotifyAsync(PayUNotifications.Json(attempt, payUOrderId));

        var response = await Client.NotifyAsync(PayUNotifications.Json(attempt, payUOrderId, totalAmount: "4000"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payment = Assert.Single(await _records.PaymentsOfOrderAsync(rows.OrderId));
        Assert.Equal(50.00m, payment.Amount);
    }

    // One attempt is one PayU order, so another PayU order with the same extOrderId is a conflict, not an overpayment.
    [Fact]
    public async Task AnotherPayUOrderOfAPaidAttempt_IsAcknowledgedAndRecordsNothingNew()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();
        var firstPayUOrderId = PayUNotifications.NewPayUOrderId();
        await Client.NotifyAsync(PayUNotifications.Json(attempt, firstPayUOrderId));

        var response = await Client.NotifyAsync(PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new OrderRecords(1, 1, 1, 0, 0), await _records.CountOrderRecordsAsync(rows.OrderId));
        Assert.Equal(firstPayUOrderId, Assert.Single(await _records.PaymentsOfOrderAsync(rows.OrderId)).TransactionId);
    }

    [Fact]
    public async Task OrderLockedTooLong_IsServiceUnavailableAndRecordsNothing()
    {
        await using var api = new PaymentApiFactory(
            database,
            settings: new Dictionary<string, string?> { ["DbLocks:LockTimeout"] = "00:00:00.200" });
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();
        await using var orderLock = await _records.HoldOrderLockAsync(rows.OrderId);

        var response = await api.CreateClient().NotifyAsync(
            PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId()));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(OrderRecords.Nothing, await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    [Fact]
    public async Task UnexpectedWriteError_ReturnsAProblemWithoutDetailsAndRecordsNothing()
    {
        await using var api = new PaymentApiFactory(
            database,
            environment: "Development",
            configureServices: services =>
                services.Replace(ServiceDescriptor.Singleton<IOutboxMessageRepository, FailingOutboxMessageRepository>()));
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();

        var response = await api.CreateClient().NotifyAsync(
            PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId()));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain(
            FailingOutboxMessageRepository.Message,
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(OrderRecords.Nothing, await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    /// <summary>
    /// The order locks do not serialize requests for different orders; both requests are held after their locks until
    /// both get there, so both pass the search for a recorded payment and the unique key decides between them.
    /// </summary>
    [Fact]
    public async Task ConcurrentSamePayUOrderForAttemptsOfTwoOrders_RecordsOnePayment()
    {
        RendezvousLockProvider? rendezvous = null;
        await using var api = new PaymentApiFactory(
            database,
            configureServices: services => services.Replace(ServiceDescriptor.Singleton<IDbLockProvider>(provider =>
                rendezvous = new RendezvousLockProvider(
                    new PostgresDbLockProvider(provider.GetRequiredService<IOptions<DbLockOptions>>()),
                    participants: 2))));
        var firstOrder = await new SettlementRows(database).WithObligationAsync();
        var secondOrder = await new SettlementRows(database).WithObligationAsync();
        var firstAttempt = await firstOrder.AddAttemptAsync();
        var secondAttempt = await secondOrder.AddAttemptAsync();
        var payUOrderId = PayUNotifications.NewPayUOrderId();

        var responses = await NotifyConcurrentlyAsync(
            api.CreateClient(),
            PayUNotifications.Json(firstAttempt, payUOrderId),
            PayUNotifications.Json(secondAttempt, payUOrderId));

        Assert.True(rendezvous?.AllArrived, "Both requests should hold their order locks at the same time.");
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Single(await _records.PaymentsOfTransactionAsync("PayU", payUOrderId));
        var counts = new[]
        {
            await _records.CountOrderRecordsAsync(firstOrder.OrderId),
            await _records.CountOrderRecordsAsync(secondOrder.OrderId),
        };
        Assert.Equal([OrderRecords.Nothing, new OrderRecords(1, 1, 1, 0, 0)], counts.OrderBy(c => c.Payments));
    }

    [Fact]
    public async Task SignedNotificationAtTheSizeLimit_IsSettled()
    {
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();
        var body = PayUNotifications.PaddedTo(
            PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId()),
            PayUNotificationsController.MaxBodyBytes);

        var response = await Client.NotifyAsync(body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new OrderRecords(1, 1, 1, 0, 0), await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    // The limit is enforced by Kestrel, which the test server does not run. Without Content-Length it applies while
    // the body is read, so a chunked body is rejected as well.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SignedNotificationOverTheSizeLimit_IsPayloadTooLargeAndRecordsNothing(bool sendContentLength)
    {
        await using var api = new PaymentApiFactory(database);
        api.UseKestrel(0);
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();
        var body = PayUNotifications.PaddedTo(
            PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId()),
            PayUNotificationsController.MaxBodyBytes + 1);
        var bytes = Encoding.UTF8.GetBytes(body);
        using var request = new HttpRequestMessage(HttpMethod.Post, PayUNotifications.Path)
        {
            Content = sendContentLength ? new ByteArrayContent(bytes) : new UnknownLengthContent(bytes),
        };
        request.Headers.TryAddWithoutValidation(PayUSignature.HeaderName, PayUNotifications.SignatureHeader(body));

        var response = await api.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(OrderRecords.Nothing, await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    [Fact]
    public async Task AmountDifferentFromTheObligation_IsAcknowledgedAndRecordsNothing()
    {
        var rows = await new SettlementRows(database).WithObligationAsync(amount: 40.00m);
        var attempt = await rows.AddAttemptAsync(amount: 50.00m);

        var response = await Client.NotifyAsync(PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OrderRecords.Nothing, await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    [Theory]
    [InlineData(SettlementWrite.Refund)]
    [InlineData(SettlementWrite.ExecuteRefund)]
    public async Task FailedRefundWrite_KeepsTheSettlementAndTheRepeatRecordsTheRefund(SettlementWrite write)
    {
        await using var api = new PaymentApiFactory(
            database, configureServices: services => OneTimeWriteFailure.Inject(services, write));
        var client = api.CreateClient();
        var rows = await new SettlementRows(database).WithObligationAsync();
        var firstAttempt = await rows.AddAttemptAsync();
        var secondAttempt = await rows.AddAttemptAsync();
        await client.NotifyAsync(PayUNotifications.Json(firstAttempt, PayUNotifications.NewPayUOrderId()));
        var overpayment = PayUNotifications.Json(secondAttempt, PayUNotifications.NewPayUOrderId());

        var failed = await client.NotifyAsync(overpayment);

        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Equal(new OrderRecords(1, 1, 1, 0, 0), await _records.CountOrderRecordsAsync(rows.OrderId));

        var repeated = await client.NotifyAsync(overpayment);

        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        Assert.Equal(new OrderRecords(2, 1, 1, 1, 1), await _records.CountOrderRecordsAsync(rows.OrderId));
        await AssertPendingFullRefundOfTheOverpaymentAsync(rows.OrderId);
    }

    [Fact]
    public async Task FailedPaymentSettledWrite_LeavesTheObligationOpenAndTheRepeatSettlesIt()
    {
        await using var api = new PaymentApiFactory(
            database,
            configureServices: services => OneTimeWriteFailure.Inject(services, SettlementWrite.PaymentSettled));
        var client = api.CreateClient();
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();
        var notification = PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId());

        var failed = await client.NotifyAsync(notification);

        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Equal(OrderRecords.Nothing, await _records.CountOrderRecordsAsync(rows.OrderId));

        var repeated = await client.NotifyAsync(notification);

        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        Assert.Equal(new OrderRecords(1, 1, 1, 0, 0), await _records.CountOrderRecordsAsync(rows.OrderId));
    }

    /// <summary>Sends every notification on its own task, all released by one start signal.</summary>
    private static async Task<HttpResponseMessage[]> NotifyConcurrentlyAsync(
        HttpClient client,
        params string[] notifications)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = notifications
            .Select(body => Task.Run(
                async () =>
                {
                    await start.Task;
                    return await client.NotifyAsync(body);
                },
                TestContext.Current.CancellationToken))
            .ToArray();

        start.SetResult();
        return await Task.WhenAll(requests);
    }

    /// <summary>
    /// The overpayment has one pending refund of its full amount, and one <c>ExecuteRefund</c> names it.
    /// </summary>
    private async Task AssertPendingFullRefundOfTheOverpaymentAsync(Guid orderId)
    {
        var payment = Assert.Single(await _records.PaymentsOfOrderAsync(orderId), p => p.Outcome == "Overpayment");
        var refund = Assert.Single(await _records.RefundsOfOrderAsync(orderId));
        Assert.Equal(
            (payment.PaymentId, "Pending", payment.Amount, payment.Currency),
            (refund.PaymentId, refund.Status, refund.Amount, refund.Currency));
        Assert.Single(
            await _records.OutboxMessagesOfOrderAsync(orderId),
            message => message.MessageType == "ExecuteRefund" && message.RefundId == refund.RefundId);
    }

    /// <summary>A body sent without <c>Content-Length</c>, i.e. chunked.</summary>
    private sealed class UnknownLengthContent(byte[] bytes) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            stream.WriteAsync(bytes).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private sealed class FailingOutboxMessageRepository : IOutboxMessageRepository
    {
        public const string Message = "Simulated outbox write failure.";

        public Task AddAsync(OutboxMessage message, ITransaction transaction, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Message);
    }
}
