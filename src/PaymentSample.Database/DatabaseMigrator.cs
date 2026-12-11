using System.Reflection;
using DbUp;
using DbUp.Builder;
using DbUp.Engine;
using DbUp.Helpers;

namespace PaymentSample.Database;

/// <summary>
/// Applies the embedded SQL migrations and the optional demo data to a PostgreSQL database.
/// </summary>
public sealed class DatabaseMigrator(string connectionString, bool logToConsole = false)
{
    public const string JournalSchema = "public";
    public const string JournalTable = "payment_schema_migrations";

    private const string MigrationsPrefix = "PaymentSample.Database.Migrations.";
    private const string SeedsPrefix = "PaymentSample.Database.Seeds.";

    private static readonly Assembly ScriptsAssembly = typeof(DatabaseMigrator).Assembly;

    /// <summary>
    /// Runs migrations that are not yet recorded in <c>public.payment_schema_migrations</c>,
    /// ordered by the number in the file name, each in its own transaction.
    /// </summary>
    public DatabaseScriptRunResult Migrate() =>
        Run(Configure(MigrationsPrefix)
            .JournalToPostgresqlTable(JournalSchema, JournalTable));

    /// <summary>
    /// Runs the demo data scripts. They are not journaled, so every call runs them again;
    /// the scripts themselves only insert missing rows.
    /// </summary>
    public DatabaseScriptRunResult SeedDemoData() =>
        Run(Configure(SeedsPrefix)
            .JournalTo(new NullJournal()));

    private UpgradeEngineBuilder Configure(string resourcePrefix)
    {
        var builder = DeployChanges.To
            .PostgresqlDatabase(connectionString)
            .WithScripts(LoadScripts(resourcePrefix))
            .WithTransactionPerScript();

        return logToConsole ? builder.LogToConsole() : builder.LogToNowhere();
    }

    /// <summary>
    /// Loads embedded scripts under their file names (e.g. <c>0001_create_payment_schema.sql</c>),
    /// so the journal records the file name rather than the resource namespace.
    /// DbUp orders scripts by this name, which keeps the numeric order.
    /// </summary>
    private static IEnumerable<SqlScript> LoadScripts(string resourcePrefix) =>
        ScriptsAssembly.GetManifestResourceNames()
            .Where(resourceName => resourceName.StartsWith(resourcePrefix, StringComparison.Ordinal))
            .Select(resourceName =>
            {
                using var stream = ScriptsAssembly.GetManifestResourceStream(resourceName)!;
                using var reader = new StreamReader(stream);
                return new SqlScript(resourceName[resourcePrefix.Length..], reader.ReadToEnd());
            })
            .ToArray();

    private static DatabaseScriptRunResult Run(UpgradeEngineBuilder builder)
    {
        var result = builder.Build().PerformUpgrade();
        return new DatabaseScriptRunResult(
            result.Successful,
            result.Scripts.Select(script => script.Name).ToArray(),
            result.Error);
    }
}

public sealed record DatabaseScriptRunResult(
    bool Successful,
    IReadOnlyList<string> ExecutedScripts,
    Exception? Error);
