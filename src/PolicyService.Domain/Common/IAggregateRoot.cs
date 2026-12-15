namespace PolicyService.Domain.Common;

/// <summary>Non-generic marker so infrastructure can find aggregates and collect their events.</summary>
public interface IAggregateRoot
{
    IReadOnlyCollection<IDomainEvent> DomainEvents { get; }

    void ClearDomainEvents();
}
