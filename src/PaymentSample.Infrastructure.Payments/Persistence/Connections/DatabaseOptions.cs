using Npgsql;

namespace PaymentSample.Infrastructure.Payments.Persistence.Connections;

/// <summary>
/// The PostgreSQL connection, bound from the <see cref="SectionName"/> section: a base connection string without
/// credentials, and the user name and password configured apart from it, e.g. in User Secrets.
/// </summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public const string MissingValuesMessage =
        "Database:ConnectionString, Database:Username and Database:Password must be set. "
        + "In Development copy database.json into this project's User Secrets; "
        + "otherwise set Database__ConnectionString, Database__Username and Database__Password.";

    public string? ConnectionString { get; set; }

    public string? Username { get; set; }

    public string? Password { get; set; }

    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(ConnectionString)
        && !string.IsNullOrWhiteSpace(Username)
        && !string.IsNullOrWhiteSpace(Password);

    /// <summary>
    /// The base connection string with the credentials. Called only for options that are <see cref="IsValid"/>, which
    /// the application checks when it starts.
    /// </summary>
    public string BuildConnectionString() =>
        new NpgsqlConnectionStringBuilder(ConnectionString)
        {
            Username = Username,
            Password = Password,
        }.ConnectionString;
}
