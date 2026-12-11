using Microsoft.Extensions.Options;
using Npgsql;
using PaymentSample.Core.Payments.Locks;
using PaymentSample.Core.Payments.Settlements.Persistence;
using PaymentSample.Core.Payments.Settlements.Services;
using PaymentSample.Core.Payments.Transactions;
using PaymentSample.Infrastructure.Payments.Persistence.Connections;
using PaymentSample.Infrastructure.Payments.Persistence.Locks;
using PaymentSample.Infrastructure.Payments.Persistence.Repositories;
using PaymentSample.Infrastructure.Payments.Persistence.Transactions;
using PaymentSample.Infrastructure.Payments.Providers.PayU;

namespace PaymentSample.Api.Payments.Registration;

/// <summary>
/// Registrations of the payment module. Core stays free of the DI library, so its registration lives in the host.
/// </summary>
public static class PaymentServiceCollectionExtensions
{
    /// <summary>
    /// The settlement use case.
    /// </summary>
    public static IServiceCollection AddPaymentSettlement(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IPaymentSettlementService, PaymentSettlementService>();

        return services;
    }

    /// <summary>
    /// PostgreSQL access, the order lock, and the reader of PayU notifications.
    /// </summary>
    public static IServiceCollection AddPaymentInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .Validate(options => options.IsValid(), DatabaseOptions.MissingValuesMessage)
            .ValidateOnStart();
        services.AddOptions<DbLockOptions>()
            .Bind(configuration.GetSection(DbLockOptions.SectionName))
            .Validate(options => options.IsValid(), DbLockOptions.InvalidLockTimeoutMessage)
            .ValidateOnStart();
        services.AddOptions<PayUOptions>()
            .Bind(configuration.GetSection(PayUOptions.SectionName))
            .Validate(options => options.IsValid(), PayUOptions.MissingSecondKeyMessage)
            .ValidateOnStart();

        // One data source for the application: it owns the connection pool.
        services.AddSingleton(provider =>
            NpgsqlDataSource.Create(provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.BuildConnectionString()));
        services.AddSingleton<ITransactionManager, PostgresTransactionManager>();
        services.AddSingleton<IDbLockProvider, PostgresDbLockProvider>();
        services.AddSingleton<IPaymentAttemptRepository, PostgresPaymentAttemptRepository>();
        services.AddSingleton<IPaymentRepository, PostgresPaymentRepository>();
        services.AddSingleton<IRefundRepository, PostgresRefundRepository>();
        services.AddSingleton<IOutboxMessageRepository, PostgresOutboxMessageRepository>();

        services.AddSingleton<IPayUNotificationReader, PayUNotificationReader>();

        return services;
    }
}
