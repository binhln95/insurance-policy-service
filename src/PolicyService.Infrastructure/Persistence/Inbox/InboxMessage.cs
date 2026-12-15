namespace PolicyService.Infrastructure.Persistence.Inbox;

/// <summary>
/// An event consumed from SQS, recorded in the same transaction as its effects, so a redelivered message is
/// recognised by its <c>eventId</c> and skipped.
/// </summary>
public sealed class InboxMessage
{
    /// <summary>The producer's <c>eventId</c>.</summary>
    public Guid Id { get; init; }

    public string Type { get; init; } = null!;

    public string Source { get; init; } = null!;

    public Guid? TenantId { get; init; }

    public DateTime ReceivedAt { get; init; }

    /// <summary>What processing did: <c>processed</c>, <c>ignored</c> (no effect) or <c>rejected</c> (could not apply; see <see cref="Error"/>).</summary>
    public string Outcome { get; init; } = null!;

    public string? Error { get; init; }
}
