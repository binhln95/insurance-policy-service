namespace PolicyService.Application.Common.Interfaces;

/// <summary>
/// Business numbers that stay unique under concurrent issuance (business document 15): backed by database sequences,
/// so two requests never get the same number and no number is reused after a rollback.
/// </summary>
public interface IPolicyNumberGenerator
{
    /// <summary>E.g. <c>POL-2026-000001</c>.</summary>
    Task<string> NextPolicyNumberAsync(DateTime utcNow, CancellationToken cancellationToken);

    /// <summary>E.g. <c>END-2026-000001</c>.</summary>
    Task<string> NextEndorsementNumberAsync(DateTime utcNow, CancellationToken cancellationToken);
}
