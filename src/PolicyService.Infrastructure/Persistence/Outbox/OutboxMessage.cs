namespace PolicyService.Infrastructure.Persistence.Outbox;

/// <summary>
/// An integration event saved in the same transaction as the aggregate change that raised it .
/// <see cref="Messaging.OutboxPublisher"/> sends unprocessed rows to the policy SNS topic.
/// Delivery is at-least-once: consumers deduplicate by <c>eventId</c>.
/// </summary>
public sealed class OutboxMessage
{
    /// <summary>The event id, also <c>eventId</c> in <see cref="Payload"/>.</summary>
    public Guid Id { get; init; }

    /// <summary>The event type, e.g. <c>PolicyIssued</c>.</summary>
    public string Type { get; init; } = null!;

    /// <summary>The <see cref="EventEnvelope"/> JSON, ready to publish.</summary>
    public string Payload { get; init; } = null!;

    public DateTime OccurredAt { get; init; }

    public DateTime? ProcessedAt { get; set; }

    public int AttemptCount { get; set; }

    public string? LastError { get; set; }
}
