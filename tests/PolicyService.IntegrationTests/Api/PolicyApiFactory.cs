using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using PolicyService.Application.Common.Exceptions;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Infrastructure.BackgroundJobs;
using PolicyService.Infrastructure.Messaging;
using PolicyService.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace PolicyService.IntegrationTests.Api;

/// <summary>
/// The real API (GraphQL, MediatR, EF Core, outbox, event processor, lifecycle job) against a throwaway Postgres
/// container. Development authentication (every permission; X-Tenant-Id / X-User-Id / X-Customer-Id headers) stands in
/// for Identity, and <see cref="FakeUnderwriting"/> for the Underwriting Service. Background loops are off: tests call
/// the event processor and the lifecycle job directly and read the outbox table.
/// </summary>
public sealed class PolicyApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly Guid DefaultTenant = Guid.Parse("00000000-0000-0000-0000-00000000d001");

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();

    public TestClock Clock { get; } = new();

    public Task InitializeAsync() => _postgres.StartAsync();

    public new Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    internal GraphQLClient GraphQL(Guid? tenantId = null, Guid? userId = null, Guid? customerId = null) =>
        new(CreateClient(), null, customerId, tenantId, userId);

    public AsyncServiceScope Scope(Guid? tenantId = null)
    {
        var scope = Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantScope>().Use(tenantId ?? DefaultTenant);
        return scope;
    }

    public PolicyDbContext Db(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<PolicyDbContext>();

    public IntegrationEventProcessor EventProcessor => Services.GetRequiredService<IntegrationEventProcessor>();

    internal PolicyLifecycleJob LifecycleJob => Services.GetServices<IHostedService>().OfType<PolicyLifecycleJob>().Single();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:PolicyDb", _postgres.GetConnectionString());
        builder.UseSetting("Database:ApplyMigrationsOnStartup", "true");
        builder.UseSetting("Auth:Disabled", "true");
        builder.UseSetting("Messaging:Sns:TopicArn", "");
        builder.UseSetting("Messaging:Sqs:QueueUrl", "");
        builder.UseSetting("Messaging:Outbox:Enabled", "false");
        builder.UseSetting("Policy:Lifecycle:Enabled", "false");
        builder.UseSetting("Policy:BusinessTimeZone", "UTC");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(Clock);
            services.RemoveAll<IUnderwritingVerifier>();
            services.AddSingleton<IUnderwritingVerifier, FakeUnderwriting>();
        });
    }
}

public sealed class TestClock : IDateTimeProvider
{
    public DateTime UtcNow { get; set; } = new(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc);
}

/// <summary>Approves every decision except <see cref="Declined"/>.</summary>
public sealed class FakeUnderwriting : IUnderwritingVerifier
{
    public static readonly Guid Declined = Guid.Parse("00000000-0000-0000-0000-0000000dec11");

    public Task VerifyApprovalAsync(UnderwritingApprovalClaim claim, CancellationToken cancellationToken) =>
        claim.UnderwritingDecisionId == Declined
            ? throw new ConflictException("policy.underwriting_not_approved", "The underwriting decision is DECLINED, not an approval.")
            : Task.CompletedTask;
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<PolicyApiFactory>
{
    public const string Name = "api";
}
