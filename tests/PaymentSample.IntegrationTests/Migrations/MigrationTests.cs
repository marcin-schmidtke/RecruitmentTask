using PaymentSample.IntegrationTests.Infrastructure;

namespace PaymentSample.IntegrationTests.Migrations;

public sealed class MigrationTests(TestDatabaseFixture database)
{
    internal static IReadOnlyList<string> SchemaMigrations { get; } =
        ["0001_create_payment_schema.sql"];

    [Fact]
    public void InitialMigration_OnEmptyDatabase_ExecutesSchemaScriptsWithoutDemoData()
    {
        Assert.True(database.InitialMigration.Successful);
        Assert.Equal(SchemaMigrations, database.InitialMigration.ExecutedScripts);
        Assert.True(database.DemoDataAbsentBeforeSeed);
    }

    [Fact]
    public async Task InitialMigration_CreatesStructureAndJournal()
    {
        Assert.Equal(
            ["outbox_messages", "payment_attempts", "payment_obligations", "payments", "refunds"],
            await database.QueryStringsAsync("""
                SELECT table_name FROM information_schema.tables
                WHERE table_schema = 'payment' AND table_type = 'BASE TABLE'
                ORDER BY table_name
                """));
        Assert.Equal(
            [
                "ix_payment_attempts_order_id",
                "ix_payments_order_id",
            ],
            await database.QueryStringsAsync("""
                SELECT indexname FROM pg_indexes
                WHERE schemaname = 'payment' AND indexname LIKE 'ix\_%'
                ORDER BY indexname
                """));
        Assert.Equal(SchemaMigrations, await ReadJournalAsync());
    }

    [Fact]
    public async Task SecondMigration_ExecutesNothingNew()
    {
        var secondRun = database.CreateMigrator().Migrate();

        Assert.True(secondRun.Successful, secondRun.Error?.ToString());
        Assert.Empty(secondRun.ExecutedScripts);
        Assert.Equal(SchemaMigrations, await ReadJournalAsync());
    }

    private Task<IReadOnlyList<string>> ReadJournalAsync() =>
        database.QueryStringsAsync("SELECT scriptname FROM public.payment_schema_migrations ORDER BY scriptname");
}
