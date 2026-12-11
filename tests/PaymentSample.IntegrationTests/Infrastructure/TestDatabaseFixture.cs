using Microsoft.Extensions.Configuration;
using Npgsql;
using PaymentSample.Core.Payments.Transactions;
using PaymentSample.Database;
using PaymentSample.Infrastructure.Payments.Persistence.Transactions;
using PaymentSample.IntegrationTests.Infrastructure;

[assembly: AssemblyFixture(typeof(TestDatabaseFixture))]

namespace PaymentSample.IntegrationTests.Infrastructure;

/// <summary>
/// One PostgreSQL database for the whole test run, created on the Compose server, migrated once and
/// dropped afterwards. The server connection comes from this project's own configuration and never
/// targets the demo database. Tests isolate their data by using their own identifiers.
/// </summary>
public sealed class TestDatabaseFixture : IAsyncLifetime
{
    private const string DatabaseNamePrefix = "payment_sample_test_";
    private const string DemoOrderId = "11111111-1111-4111-8111-111111111111";

    private readonly string _serverConnectionString = LoadServerConnectionString();

    public TestDatabaseFixture()
    {
        Name = DatabaseNamePrefix + Guid.NewGuid().ToString("N");
        ConnectionString = new NpgsqlConnectionStringBuilder(_serverConnectionString) { Database = Name }.ConnectionString;
        DataSource = NpgsqlDataSource.Create(ConnectionString);
    }

    public string Name { get; }

    public string ConnectionString { get; }

    /// <summary>The data source the infrastructure under test uses, as the application registers one.</summary>
    public NpgsqlDataSource DataSource { get; }

    /// <summary>Result of the first migration run, executed on the freshly created, empty database.</summary>
    public DatabaseScriptRunResult InitialMigration { get; private set; } = null!;

    /// <summary>Whether the demo obligation was absent after the initial migration, before any seeding.</summary>
    public bool DemoDataAbsentBeforeSeed { get; private set; }

    public async ValueTask InitializeAsync()
    {
        await ExecuteOnServerAsync($"CREATE DATABASE {Name}");

        InitialMigration = CreateMigrator().Migrate();
        if (!InitialMigration.Successful)
        {
            throw new InvalidOperationException("Migrating the test database failed.", InitialMigration.Error);
        }

        DemoDataAbsentBeforeSeed = await ScalarAsync<long>(
            $"SELECT count(*) FROM payment.payment_obligations WHERE order_id = '{DemoOrderId}'") == 0;
    }

    public async ValueTask DisposeAsync()
    {
        await DataSource.DisposeAsync();

        // Idle pooled connections of this database would otherwise outlive it.
        await using (var pooled = new NpgsqlConnection(ConnectionString))
        {
            NpgsqlConnection.ClearPool(pooled);
        }

        await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS {Name} WITH (FORCE)");
    }

    public DatabaseMigrator CreateMigrator() => new(ConnectionString);

    /// <summary>
    /// Opens a transaction of the infrastructure under test, as the settlement does: writing repository methods require
    /// one.
    /// </summary>
    public Task<ITransaction> BeginTransactionAsync() =>
        new PostgresTransactionManager(DataSource).BeginTransactionAsync(TestContext.Current.CancellationToken);

    /// <summary>
    /// Runs the writes in one transaction of the infrastructure under test and commits it.
    /// </summary>
    public async Task<T> InTransactionAsync<T>(Func<ITransaction, Task<T>> write)
    {
        await using var transaction = await BeginTransactionAsync();
        var result = await write(transaction);
        await transaction.CommitAsync();
        return result;
    }

    public Task InTransactionAsync(Func<ITransaction, Task> write) =>
        InTransactionAsync(async transaction =>
        {
            await write(transaction);
            return true;
        });

    /// <summary>Opens a new connection, so assertions read committed state rather than state of the writer's session.</summary>
    public async Task<NpgsqlConnection> OpenConnectionAsync()
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    public async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = CreateCommand(sql, connection, parameters);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = CreateCommand(sql, connection, parameters);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    public async Task<IReadOnlyList<string>> QueryStringsAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = CreateCommand(sql, connection, parameters);
        await using var reader = await command.ExecuteReaderAsync();

        var values = new List<string>();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    private static NpgsqlCommand CreateCommand(
        string sql, NpgsqlConnection connection, (string Name, object Value)[] parameters)
    {
        var command = new NpgsqlCommand(sql, connection);
        foreach (var (parameterName, value) in parameters)
        {
            command.Parameters.AddWithValue(parameterName, value);
        }

        return command;
    }

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_serverConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static string LoadServerConnectionString()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .AddUserSecrets<TestDatabaseFixture>(optional: true)
            .AddEnvironmentVariables()
            .Build();

        return DatabaseConnectionString.FromConfiguration(configuration);
    }
}
