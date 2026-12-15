using PolicyService.Application.Common.Interfaces;

namespace PolicyService.Infrastructure.Services;

/// <summary>Scoped: set from the <c>x-correlation-id</c> header by the API, or from the consumed event by the consumer.</summary>
internal sealed class CorrelationContext : ICorrelationContext
{
    private string? _correlationId;

    public string CorrelationId => _correlationId ??= Guid.NewGuid().ToString();

    public Guid? CausationId { get; private set; }

    public void Set(string correlationId, Guid? causationId)
    {
        _correlationId = string.IsNullOrWhiteSpace(correlationId) ? Guid.NewGuid().ToString() : correlationId.Trim()[..Math.Min(100, correlationId.Trim().Length)];
        CausationId = causationId;
    }
}
