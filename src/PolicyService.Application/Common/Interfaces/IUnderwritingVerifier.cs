namespace PolicyService.Application.Common.Interfaces;

/// <summary>What an issuePolicy caller claims: this application was approved by this underwriting decision.</summary>
public sealed record UnderwritingApprovalClaim(Guid ApplicationId, Guid UnderwritingDecisionId, Guid CustomerId, Guid ProductId);

/// <summary>
/// Checks a claimed underwriting approval with the Underwriting Service before an API issuance (business document 3.2:
/// "do not trust an incoming payload"). Event issuance needs no call: Quotation only sends ApplicationApproved after
/// Underwriting approved the application.
/// </summary>
public interface IUnderwritingVerifier
{
    /// <exception cref="Exceptions.ConflictException">The decision is not an approval of that application, customer and product.</exception>
    /// <exception cref="Exceptions.IntegrationException">Underwriting could not be asked.</exception>
    Task VerifyApprovalAsync(UnderwritingApprovalClaim claim, CancellationToken cancellationToken);
}
