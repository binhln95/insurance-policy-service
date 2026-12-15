using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Npgsql;
using PolicyService.Application.Common.Exceptions;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Domain.Common;
using PolicyService.Domain.Endorsements;
using PolicyService.Domain.Policies;
using PolicyService.Domain.Renewals;
using PolicyService.Infrastructure.Persistence.Converters;
using PolicyService.Infrastructure.Persistence.Inbox;
using PolicyService.Infrastructure.Persistence.Outbox;

namespace PolicyService.Infrastructure.Persistence;

/// <summary>The service's own database (schema <c>policy</c>): policies, endorsements, renewals, outbox and inbox.</summary>
public sealed class PolicyDbContext(
    DbContextOptions<PolicyDbContext> options,
    IDateTimeProvider dateTimeProvider,
    ITenantContext tenantContext,
    ICorrelationContext correlation)
    : DbContext(options), IUnitOfWork
{
    public const string Schema = "policy";

    // Shadow properties added to every aggregate root: kept out of the domain model.
    public const string CreatedAt = nameof(CreatedAt);
    public const string UpdatedAt = nameof(UpdatedAt);
    public const string RowVersion = nameof(RowVersion);

    public const string PolicyNumberSequence = "policy_number_seq";
    public const string EndorsementNumberSequence = "endorsement_number_seq";

    internal const string PolicyNumberIndex = "ux_policies_policy_number";
    internal const string ApplicationIndex = "ux_policies_tenant_id_application_id";
    internal const string IdempotencyIndex = "ux_policies_tenant_id_idempotency_key";
    internal const string PreviousPolicyIndex = "ux_policies_tenant_id_previous_policy_id";
    internal const string EndorsementNumberIndex = "ux_policy_endorsements_endorsement_number";
    internal const string PendingEndorsementIndex = "ux_policy_endorsements_tenant_id_policy_id_pending";
    internal const string OpenRenewalIndex = "ux_policy_renewals_tenant_id_policy_id_open";

    /// <summary>Unique indexes that back business rules, and the conflict each violation means.</summary>
    private static readonly Dictionary<string, (string Code, string Message)> UniqueRules = new()
    {
        [PolicyNumberIndex] = ("policy.number_conflict", "The policy number was already taken. Retry."),
        [ApplicationIndex] = ("policy.already_issued", "The application already produced a policy."),
        [IdempotencyIndex] = ("policy.duplicate_request", "A request with this idempotency key was just processed. Retry to get its policy."),
        [PreviousPolicyIndex] = ("renewal.already_renewed", "The policy was already renewed."),
        [EndorsementNumberIndex] = ("endorsement.number_conflict", "The endorsement number was already taken. Retry."),
        [PendingEndorsementIndex] = ("endorsement.pending_exists", "The policy already has an endorsement waiting for approval."),
        [OpenRenewalIndex] = ("renewal.exists", "The policy already has an open or completed renewal."),
    };

    public DbSet<Policy> Policies => Set<Policy>();

    public DbSet<PolicyEndorsement> Endorsements => Set<PolicyEndorsement>();

    public DbSet<PolicyRenewal> Renewals => Set<PolicyRenewal>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    /// <summary>Read by the tenant query filters, per query. <c>null</c> (no tenant) matches nothing.</summary>
    private Guid? CurrentTenantId => tenantContext.TenantId;

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        StampChangedAggregates(dateTimeProvider.UtcNow);
        MoveDomainEventsToOutbox();

        try
        {
            return await base.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyException(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
                                           {
                                               SqlState: PostgresErrorCodes.UniqueViolation,
                                               ConstraintName: { } constraint,
                                           }
                                           && UniqueRules.ContainsKey(constraint))
        {
            var rule = UniqueRules[((PostgresException)ex.InnerException).ConstraintName!];
            throw new ConflictException(rule.Code, rule.Message, ex);
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<PolicyId>().HaveConversion<PolicyIdConverter>();
        configurationBuilder.Properties<EndorsementId>().HaveConversion<EndorsementIdConverter>();
        configurationBuilder.Properties<RenewalId>().HaveConversion<RenewalIdConverter>();

        Enum<PolicyStatus>(configurationBuilder);
        Enum<IssuanceChannel>(configurationBuilder);
        Enum<PaymentFrequency>(configurationBuilder);
        Enum<EndorsementType>(configurationBuilder, 50);
        Enum<EndorsementStatus>(configurationBuilder);
        Enum<RenewalStatus>(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        // Business numbers come from sequences: unique under concurrent issuance, never reused.
        modelBuilder.HasSequence<long>(PolicyNumberSequence, Schema);
        modelBuilder.HasSequence<long>(EndorsementNumberSequence, Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PolicyDbContext).Assembly);

        modelBuilder.Entity<Policy>().HasQueryFilter(p => p.TenantId == CurrentTenantId);
        modelBuilder.Entity<PolicyEndorsement>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<PolicyRenewal>().HasQueryFilter(r => r.TenantId == CurrentTenantId);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes()
                     .Where(t => typeof(IAggregateRoot).IsAssignableFrom(t.ClrType))
                     .ToList())
        {
            var entity = modelBuilder.Entity(entityType.ClrType);
            entity.Ignore(nameof(IAggregateRoot.DomainEvents));
            entity.Property<DateTime>(CreatedAt);
            entity.Property<DateTime>(UpdatedAt);
            // Business document 4.1 "Version": the optimistic-concurrency token of the whole aggregate.
            entity.Property<long>(RowVersion).HasColumnName("version").IsConcurrencyToken();
        }
    }

    private static void Enum<TEnum>(ModelConfigurationBuilder builder, int maxLength = 30)
        where TEnum : struct, System.Enum =>
        builder.Properties<TEnum>().HaveConversion<SnakeCaseEnumConverter<TEnum>>().HaveMaxLength(maxLength);

    /// <summary>
    /// Sets timestamps and bumps <c>version</c> for every aggregate that changed, including when only a child row changed
    /// (a new history entry or coverage). Two requests changing the same policy at once cannot both succeed.
    /// </summary>
    private void StampChangedAggregates(DateTime utcNow)
    {
        var changedRoots = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var entry in ChangeTracker.Entries().ToList())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached)
            {
                continue;
            }

            if (FindAggregateRoot(entry) is { } root)
            {
                changedRoots.Add(root);
            }
        }

        foreach (var root in changedRoots)
        {
            var entry = Entry(root);
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Property(CreatedAt).CurrentValue = utcNow;
                    entry.Property(UpdatedAt).CurrentValue = utcNow;
                    entry.Property(RowVersion).CurrentValue = 1L;
                    break;

                case EntityState.Modified or EntityState.Unchanged:
                    entry.Property(UpdatedAt).CurrentValue = utcNow;
                    entry.Property(RowVersion).CurrentValue = (long)entry.Property(RowVersion).OriginalValue! + 1;
                    break;
            }
        }
    }

    /// <summary>Walks up from a changed entry to the aggregate root that owns it.</summary>
    private object? FindAggregateRoot(EntityEntry entry)
    {
        if (entry.Entity is IAggregateRoot)
        {
            return entry.Entity;
        }

        foreach (var foreignKey in entry.Metadata.GetForeignKeys())
        {
            if (foreignKey.PrincipalToDependent is null)
            {
                continue;
            }

            var keyValues = foreignKey.Properties
                .Select(p => entry.State == EntityState.Deleted ? entry.Property(p.Name).OriginalValue : entry.Property(p.Name).CurrentValue)
                .ToArray();

            var owner = ChangeTracker.Entries()
                .FirstOrDefault(e => e.Metadata == foreignKey.PrincipalEntityType
                                     && foreignKey.PrincipalKey.Properties
                                         .Select(p => e.Property(p.Name).CurrentValue)
                                         .SequenceEqual(keyValues));

            if (owner is not null && FindAggregateRoot(owner) is { } root)
            {
                return root;
            }
        }

        return null;
    }

    /// <summary>
    /// Transactional outbox: every domain event becomes an outbox message, saved in the same transaction as the state
    /// change that raised it, with the current correlation and causation ids.
    /// </summary>
    private void MoveDomainEventsToOutbox()
    {
        var aggregates = ChangeTracker.Entries<IAggregateRoot>()
            .Select(e => e.Entity)
            .Where(a => a.DomainEvents.Count > 0)
            .ToList();

        foreach (var aggregate in aggregates)
        {
            foreach (var domainEvent in aggregate.DomainEvents)
            {
                OutboxMessages.Add(new OutboxMessage
                {
                    Id = domainEvent.EventId,
                    Type = EventEnvelope.EventType(domainEvent),
                    Payload = EventEnvelope.Serialize(domainEvent, correlation.CorrelationId, correlation.CausationId),
                    OccurredAt = domainEvent.OccurredOnUtc,
                });
            }

            aggregate.ClearDomainEvents();
        }
    }
}
