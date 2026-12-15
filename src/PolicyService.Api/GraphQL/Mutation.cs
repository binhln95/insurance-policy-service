using HotChocolate.Authorization;
using MediatR;
using PolicyService.Api.Auth;
using PolicyService.Api.GraphQL.Types;
using PolicyService.Application.Features.Policies.Common;

namespace PolicyService.Api.GraphQL;

/// <summary>
/// Root mutation type (business document 9.2): one explicit business command per mutation. Resolvers stay thin: map the
/// input to a MediatR command and send it.
/// </summary>
public sealed class Mutation
{
    /// <summary>
    /// Issues a policy for an application approved by Underwriting (the decision is verified with Underwriting).
    /// Idempotent per idempotencyKey; CONFLICT if the application already has a policy.
    /// </summary>
    [Authorize(Policy = Permissions.Issue)]
    public Task<PolicyDto> IssuePolicy(IssuePolicyInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    /// <summary>
    /// Activates a PENDING_ACTIVATION policy whose effective date has come. With paymentReference, first records the
    /// required payment of a PENDING_PAYMENT policy.
    /// </summary>
    [Authorize(Policy = Permissions.Update)]
    public Task<PolicyDto> ActivatePolicy(ActivatePolicyInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    /// <summary>Cancels the contract with a reason and an effective date inside the policy period. Refunds are Payment's.</summary>
    [Authorize(Policy = Permissions.Cancel)]
    public Task<PolicyDto> CancelPolicy(CancelPolicyInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    [Authorize(Policy = Permissions.Update)]
    public Task<PolicyDto> SuspendPolicy(SuspendPolicyInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    [Authorize(Policy = Permissions.Update)]
    public Task<PolicyDto> ReinstatePolicy(ReinstatePolicyInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    /// <summary>Records the metadata of a policy document already stored in S3.</summary>
    [Authorize(Policy = Permissions.Update)]
    public Task<PolicyDocumentDto> AddPolicyDocument(AddPolicyDocumentInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    /// <summary>Requests a change to the policy. It waits for approval; one pending endorsement per policy.</summary>
    [Authorize(Policy = Permissions.Endorse)]
    public Task<EndorsementDto> CreateEndorsement(CreateEndorsementInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    /// <summary>Approves an endorsement and applies it to the policy. The approver must not be the requester.</summary>
    [Authorize(Policy = Permissions.Approve)]
    public Task<EndorsementDto> ApproveEndorsement(ApproveEndorsementInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    [Authorize(Policy = Permissions.Approve)]
    public Task<EndorsementDto> RejectEndorsement(RejectEndorsementInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    /// <summary>Offers to renew an ACTIVE or EXPIRED policy (default: next day after expiry, same length, same premium).</summary>
    [Authorize(Policy = Permissions.Renew)]
    public Task<RenewalDto> CreateRenewal(CreateRenewalInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    /// <summary>Approves a renewal offer: issues the renewal policy, linked to the previous one.</summary>
    [Authorize(Policy = Permissions.Issue)]
    public Task<RenewalDto> ApproveRenewal(ApproveRenewalInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);

    [Authorize(Policy = Permissions.Renew)]
    public Task<RenewalDto> DeclineRenewal(DeclineRenewalInput input, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(input.ToCommand(), cancellationToken);
}
