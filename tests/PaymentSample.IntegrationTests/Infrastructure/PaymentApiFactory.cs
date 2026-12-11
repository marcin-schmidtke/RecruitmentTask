using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace PaymentSample.IntegrationTests.Infrastructure;

/// <summary>
/// The API host on the test database. Settings of this factory come last, so they override appsettings.json and
/// User Secrets: the API never reaches the demo database.
/// </summary>
public sealed class PaymentApiFactory(
    TestDatabaseFixture database,
    string environment = "Testing",
    IReadOnlyDictionary<string, string?>? settings = null,
    Action<IServiceCollection>? configureServices = null) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var connection = new NpgsqlConnectionStringBuilder(database.ConnectionString);
        var testSettings = new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = database.ConnectionString,
            ["Database:Username"] = connection.Username,
            ["Database:Password"] = connection.Password,
            ["PayU:SecondKey"] = PayUNotifications.SecondKey,
        };
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            testSettings[key] = value;
        }

        builder.UseEnvironment(environment);
        builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(testSettings));
        if (configureServices is not null)
        {
            builder.ConfigureTestServices(configureServices);
        }
    }
}
