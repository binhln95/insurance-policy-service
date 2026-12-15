namespace PolicyService.Application.Common.Interfaces;

/// <summary>
/// Tracing ids written into every published event envelope (section 9.2): <see cref="CorrelationId"/> follows one
/// business flow across services (from the <c>x-correlation-id</c> header, or the consumed event's), and
/// <see cref="CausationId"/> is the id of the event that caused this work, if any.
/// </summary>
public interface ICorrelationContext
{
    string CorrelationId { get; }

    Guid? CausationId { get; }

    void Set(string correlationId, Guid? causationId);
}
