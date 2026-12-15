namespace PolicyService.Domain.Common;

public interface IDomainEvent
{
    Guid EventId { get; }

    DateTime OccurredOnUtc { get; }
}

/// <summary>Base record for domain events. Events are immutable facts named in the past tense.</summary>
public abstract record DomainEvent(DateTime OccurredOnUtc) : IDomainEvent
{
    public Guid EventId { get; init; } = Uuid7.NewGuid();
}

/// <summary>
/// An event of a tenant-owned aggregate. Becomes an integration event (outbox → SNS) whose envelope carries
/// <see cref="TenantId"/>. Event data holds ids, numbers, statuses and amounts only: never personal data.
/// </summary>
public abstract record TenantDomainEvent(Guid TenantId, DateTime OccurredOnUtc) : DomainEvent(OccurredOnUtc);
