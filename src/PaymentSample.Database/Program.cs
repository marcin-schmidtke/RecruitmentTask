using Microsoft.Extensions.Hosting;
using PaymentSample.Database;

const string SeedDemoArgument = "--seed-demo";

// --seed-demo is a program flag, not a configuration key. It is removed before the
// command-line configuration provider sees it, so it cannot consume the next argument as its value.
var seedDemo = args.Contains(SeedDemoArgument, StringComparer.OrdinalIgnoreCase);
var configurationArgs = args
    .Where(argument => !string.Equals(argument, SeedDemoArgument, StringComparison.OrdinalIgnoreCase))
    .ToArray();

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = configurationArgs,
    ContentRootPath = AppContext.BaseDirectory,
});

string connectionString;
try
{
    connectionString = DatabaseConnectionString.FromConfiguration(builder.Configuration);
}
catch (InvalidOperationException exception)
{
    Console.Error.WriteLine(
        $"Environment '{builder.Environment.EnvironmentName}': {exception.Message}");
    return 1;
}

var migrator = new DatabaseMigrator(connectionString, logToConsole: true);

var migration = migrator.Migrate();
if (!migration.Successful)
{
    Console.Error.WriteLine($"Migration failed: {migration.Error?.Message}");
    return 1;
}

Console.WriteLine($"Migrations applied: {migration.ExecutedScripts.Count}.");

if (seedDemo)
{
    var seed = migrator.SeedDemoData();
    if (!seed.Successful)
    {
        Console.Error.WriteLine($"Demo data seeding failed: {seed.Error?.Message}");
        return 1;
    }

    Console.WriteLine("Demo data seeded.");
}

return 0;
