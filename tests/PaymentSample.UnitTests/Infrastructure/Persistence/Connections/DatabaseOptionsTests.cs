using Npgsql;
using PaymentSample.Infrastructure.Payments.Persistence.Connections;

namespace PaymentSample.UnitTests.Infrastructure.Persistence.Connections;

public sealed class DatabaseOptionsTests
{
    [Fact]
    public void BuildConnectionString_AddsTheSeparatelyConfiguredCredentials()
    {
        var options = new DatabaseOptions
        {
            ConnectionString = "Host=127.0.0.1;Port=55432;Database=payment_sample",
            Username = "user",
            Password = "secret",
        };

        var builder = new NpgsqlConnectionStringBuilder(options.BuildConnectionString());

        Assert.Equal("127.0.0.1", builder.Host);
        Assert.Equal(55432, builder.Port);
        Assert.Equal("payment_sample", builder.Database);
        Assert.Equal("user", builder.Username);
        Assert.Equal("secret", builder.Password);
    }

    [Theory]
    [InlineData(null, "user", "secret")]
    [InlineData("Host=localhost", " ", "secret")]
    [InlineData("Host=localhost", "user", null)]
    public void MissingValue_IsInvalid(
        string? connectionString,
        string? username,
        string? password)
    {
        var options = new DatabaseOptions
        {
            ConnectionString = connectionString,
            Username = username,
            Password = password,
        };

        Assert.False(options.IsValid());
    }
}
