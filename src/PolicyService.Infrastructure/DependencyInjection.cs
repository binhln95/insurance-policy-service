using Amazon.SimpleNotificationService;
using Amazon.SQS;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Infrastructure.BackgroundJobs;
using PolicyService.Infrastructure.Integrations;
using PolicyService.Infrastructure.Messaging;
using PolicyService.Infrastructure.Persistence;
using PolicyService.Infrastructure.Persistence.Repositories;
using PolicyService.Infrastructure.Services;

namespace PolicyService.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "PolicyDb";

    /// <remarks>
    /// The host must also register <see cref="ITenantContext"/>, <see cref="ITenantScope"/> (one scoped instance for both)
    /// and <see cref="ICurrentUser"/>: the API reads them from the access token.
    /// </remarks>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IDateTimeProvider, DateTimeProvider>();
        services.AddSingleton<IBusinessCalendar, BusinessCalendar>();
        services.AddScoped<ICorrelationContext, CorrelationContext>();

        // Read when the DbContext is first created, so tests and hosts can override configuration after registration.
        services.AddDbContext<PolicyDbContext>((sp, options) =>
        {
            var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");
            options.UsePolicyDatabase(connectionString);
        });

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<PolicyDbContext>());
        services.AddScoped<IPolicyNumberGenerator, PolicyNumberGenerator>();

        // One generic repository for every aggregate root.
        services.AddScoped(typeof(IRepository<,>), typeof(Repository<,>));
        services.AddScoped(typeof(IReadRepository<,>), typeof(Repository<,>));

        services.AddOptions<UnderwritingOptions>().BindConfiguration(UnderwritingOptions.SectionName);
        services.AddHttpClient<IUnderwritingVerifier, UnderwritingVerifier>();

        services.AddHostedService<PolicyLifecycleJob>();

        AddMessaging(services);
        return services;
    }

    /// <summary>
    /// Npgsql + snake_case naming, shared by the app, design-time tooling and tests. Split queries: a policy has five
    /// owned collections, which one joined query would multiply.
    /// </summary>
    public static DbContextOptionsBuilder UsePolicyDatabase(this DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsHistoryTable("__ef_migrations_history", PolicyDbContext.Schema)
                .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
            .UseSnakeCaseNamingConvention();

    private static void AddMessaging(IServiceCollection services)
    {
        services.AddOptions<MessagingOptions>().BindConfiguration(MessagingOptions.SectionName);

        // Credentials and region come from the SDK's default chain: the ECS task role on AWS, environment variables locally.
        services.AddSingleton<IAmazonSimpleNotificationService>(sp =>
        {
            var config = new AmazonSimpleNotificationServiceConfig();
            sp.GetRequiredService<IOptions<MessagingOptions>>().Value.Aws.Apply(config);
            return new AmazonSimpleNotificationServiceClient(config);
        });
        services.AddSingleton<IAmazonSQS>(sp =>
        {
            var config = new AmazonSQSConfig();
            sp.GetRequiredService<IOptions<MessagingOptions>>().Value.Aws.Apply(config);
            return new AmazonSQSClient(config);
        });

        services.AddSingleton<IEventPublisher>(sp =>
            string.IsNullOrWhiteSpace(sp.GetRequiredService<IOptions<MessagingOptions>>().Value.Sns.TopicArn)
                ? ActivatorUtilities.CreateInstance<LoggingEventPublisher>(sp)
                : ActivatorUtilities.CreateInstance<SnsEventPublisher>(sp));

        services.AddSingleton<IntegrationEventProcessor>();
        services.AddHostedService<OutboxPublisher>();
        services.AddHostedService<SqsInboxConsumer>();
    }
}
