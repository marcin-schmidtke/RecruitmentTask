using Microsoft.Extensions.Configuration;
using Npgsql;

namespace PaymentSample.Database;

/// <summary>
/// Builds the PostgreSQL connection string from the base <c>Database:ConnectionString</c>
/// (without credentials) and the separately configured <c>Database:Username</c> and <c>Database:Password</c>.
/// </summary>
public static class DatabaseConnectionString
{
    public const string ConnectionStringKey = "Database:ConnectionString";
    public const string UsernameKey = "Database:Username";
    public const string PasswordKey = "Database:Password";

    public static string FromConfiguration(IConfiguration configuration)
    {
        string[] requiredKeys = [ConnectionStringKey, UsernameKey, PasswordKey];
        var missingKeys = requiredKeys
            .Where(key => string.IsNullOrWhiteSpace(configuration[key]))
            .ToArray();

        if (missingKeys.Length > 0)
        {
            throw new InvalidOperationException(
                $"Missing configuration value(s): {string.Join(", ", missingKeys)}. " +
                "In Development copy database.json into this project's User Secrets; " +
                "otherwise set Database__ConnectionString, Database__Username and Database__Password.");
        }

        var builder = new NpgsqlConnectionStringBuilder(configuration[ConnectionStringKey])
        {
            Username = configuration[UsernameKey],
            Password = configuration[PasswordKey],
        };

        return builder.ConnectionString;
    }
}
