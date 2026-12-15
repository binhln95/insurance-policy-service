using HotChocolate.Authorization;
using MediatR;
using PolicyService.Api.Auth;
using PolicyService.Api.GraphQL.Types;
using PolicyService.Application.Common.Models;
using PolicyService.Application.Features.Endorsements;
using PolicyService.Application.Features.Policies;
using PolicyService.Application.Features.Policies.Common;
using PolicyService.Application.Features.Renewals;

namespace PolicyService.Api.GraphQL;

/// <summary>Root query type (business document 9.1). Resolvers stay thin: map arguments to a MediatR request and send it.</summary>
public sealed class Query
{
    /// <summary>A policy of the caller's tenant (a customer: only their own), or null.</summary>
    [Authorize(Policy = Permissions.Read)]
    public Task<PolicyDto?> Policy(Guid id, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetPolicyQuery(id), cancellationToken);

    [Authorize(Policy = Permissions.Read)]
    public Task<PolicyDto?> PolicyByNumber(string policyNumber, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetPolicyByNumberQuery(policyNumber), cancellationToken);

    /// <summary>Policies, newest issuance first. Filter by customer, product, status, application or period.</summary>
    [Authorize(Policy = Permissions.Read)]
    public Task<PagedResult<PolicyDto>> Policies(
        [Service] ISender sender, CancellationToken cancellationToken, PolicyFilterInput? filter = null, PaginationInput? pagination = null)
    {
        var f = filter ?? new PolicyFilterInput();
        var p = pagination ?? new PaginationInput();
        return sender.Send(new SearchPoliciesQuery(new PolicyFilter(
            f.CustomerId, f.ProductId, f.Status, f.ApplicationId, f.EffectiveFrom, f.EffectiveTo, f.ExpirationFrom, f.ExpirationTo, p.Page, p.PageSize)),
            cancellationToken);
    }

    /// <summary>The policy's endorsements, newest first.</summary>
    [Authorize(Policy = Permissions.Read)]
    public Task<IReadOnlyList<EndorsementDto>> PolicyEndorsements(Guid policyId, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetPolicyEndorsementsQuery(policyId), cancellationToken);

    [Authorize(Policy = Permissions.Read)]
    public Task<EndorsementDto?> PolicyEndorsement(Guid id, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetEndorsementQuery(id), cancellationToken);

    /// <summary>The policy's audit trail, oldest first.</summary>
    [Authorize(Policy = Permissions.Read)]
    public Task<IReadOnlyList<PolicyHistoryDto>> PolicyHistory(Guid policyId, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetPolicyHistoryQuery(policyId), cancellationToken);

    [Authorize(Policy = Permissions.Read)]
    public Task<IReadOnlyList<PolicyDocumentDto>> PolicyDocuments(Guid policyId, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetPolicyDocumentsQuery(policyId), cancellationToken);

    /// <summary>The policy's renewal offers, newest first.</summary>
    [Authorize(Policy = Permissions.Read)]
    public Task<IReadOnlyList<RenewalDto>> PolicyRenewals(Guid policyId, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetPolicyRenewalsQuery(policyId), cancellationToken);
}
