using Microsoft.Extensions.Options;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Domain.Policies;

namespace PolicyService.Application.Features.Policies.Common;

/// <summary>
/// The issuance steps shared by every channel (API, Quotation's event, renewal): product payment rule, policy number,
/// aggregate creation. The caller saves, so the policy, its history and the PolicyIssued outbox row commit together.
/// </summary>
internal sealed class PolicyIssuer(
    IRepository<Policy, PolicyId> policies,
    IPolicyNumberGenerator numbers,
    IOptions<PolicyServiceOptions> options,
    IDateTimeProvider clock)
{
    public bool PaymentRequiredFor(Guid productId) => options.Value.Issuance.PaymentRequiredFor(productId);

    public Task<Policy?> FindByApplicationAsync(Guid applicationId, CancellationToken cancellationToken) =>
        policies.FirstOrDefaultAsync(new PolicyByApplicationSpec(applicationId), cancellationToken);

    public async Task<Policy> IssueAsync(PolicyIssuance terms, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var number = await numbers.NextPolicyNumberAsync(now, cancellationToken);
        var policy = Policy.Issue(terms, number, now);
        policies.Add(policy);
        return policy;
    }
}
