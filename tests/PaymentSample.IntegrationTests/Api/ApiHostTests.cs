using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PaymentSample.Infrastructure.Payments.Persistence.Connections;
using PaymentSample.Infrastructure.Payments.Persistence.Locks;
using PaymentSample.Infrastructure.Payments.Providers.PayU;
using PaymentSample.IntegrationTests.Infrastructure;

namespace PaymentSample.IntegrationTests.Api;

/// <summary>
/// Hosting of the API: the OpenAPI document and Swagger UI outside Production only, and checks at startup.
/// </summary>
public sealed class ApiHostTests(TestDatabaseFixture database)
{
    private const string OpenApiPath = "/swagger/v1/swagger.json";
    private const string SwaggerUiPath = "/swagger/index.html";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Development_ServesSwaggerUiAndTheOpenApiDocument()
    {
        await using var api = new PaymentApiFactory(database, environment: "Development");
        var client = api.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(SwaggerUiPath, CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(OpenApiPath, CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Production_HidesSwaggerButServesTheWebhook()
    {
        await using var api = new PaymentApiFactory(database, environment: "Production");
        var client = api.CreateClient();
        var rows = await new SettlementRows(database).WithObligationAsync();
        var attempt = await rows.AddAttemptAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(SwaggerUiPath, CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(OpenApiPath, CancellationToken)).StatusCode);
        var response = await client.NotifyAsync(PayUNotifications.Json(attempt, PayUNotifications.NewPayUOrderId()));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task OpenApiDocument_DescribesTheWebhook()
    {
        await using var api = new PaymentApiFactory(database, environment: "Development");
        using var document = JsonDocument.Parse(
            await api.CreateClient().GetStringAsync(OpenApiPath, CancellationToken));

        var operation = document.RootElement.GetProperty("paths").GetProperty(PayUNotifications.Path).GetProperty("post");
        Assert.False(string.IsNullOrWhiteSpace(operation.GetProperty("summary").GetString()));
        Assert.Contains("OpenPayu-Signature", operation.GetProperty("description").GetString());
        Assert.Contains(
            operation.GetProperty("parameters").EnumerateArray(),
            parameter => parameter.GetProperty("name").GetString() == "OpenPayu-Signature"
                && parameter.GetProperty("in").GetString() == "header");
        var order = operation.GetProperty("requestBody").GetProperty("content").GetProperty("application/json")
            .GetProperty("schema").GetProperty("properties").GetProperty("order").GetProperty("properties");
        Assert.Equal(
            ["currencyCode", "extOrderId", "orderId", "status", "totalAmount"],
            order.EnumerateObject().Select(property => property.Name).Order());

        var responses = operation.GetProperty("responses");
        Assert.Equal(
            ["200", "413", "500", "503"],
            responses.EnumerateObject().Select(response => response.Name).Order());
        Assert.All(
            responses.EnumerateObject(),
            response => Assert.False(string.IsNullOrWhiteSpace(response.Value.GetProperty("description").GetString())));
    }

    public static TheoryData<string, string, string> InvalidSettings() => new()
    {
        // key, invalid value, expected validation message
        { "DbLocks:LockTimeout", "00:00:00", DbLockOptions.InvalidLockTimeoutMessage },
        { "Database:Password", "", DatabaseOptions.MissingValuesMessage },
        { "PayU:SecondKey", " ", PayUOptions.MissingSecondKeyMessage },
    };

    [Theory]
    [MemberData(nameof(InvalidSettings))]
    public void InvalidSetting_StopsTheApplication(string key, string value, string expectedMessage)
    {
        using var api = new PaymentApiFactory(database, settings: new Dictionary<string, string?> { [key] = value });

        var exception = Assert.Throws<OptionsValidationException>(() => api.CreateClient());

        Assert.Equal([expectedMessage], exception.Failures);
    }
}
