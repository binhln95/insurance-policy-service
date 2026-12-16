using Microsoft.Extensions.Logging;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Application.Common.Messaging;
using PolicyService.Application.Common.Models;
using PolicyService.Application.Features.Policies.Common;
using PolicyService.Domain.Policies;

namespace PolicyService.Application.Features.Policies;

// Business document 6.2. A customer token only ever sees the customer's own policies: others read as null / empty.

public sealed record GetPolicyQuery(Guid Id) : IQuery<PolicyDto?>;

internal sealed class GetPolicyHandler(IReadRepository<Policy, PolicyId> policies, ICurrentUser user) : IQueryHandler<GetPolicyQuery, PolicyDto?>
{
    public async Task<PolicyDto?> Handle(GetPolicyQuery request, CancellationToken cancellationToken) =>
        (await policies.FirstOrDefaultAsync(new PolicyByIdSpec(new PolicyId(request.Id), user.CustomerId), cancellationToken))?.ToDto();
}

public sealed record GetPolicyByNumberQuery(string PolicyNumber) : IQuery<PolicyDto?>;

internal sealed class GetPolicyByNumberHandler(IReadRepository<Policy, PolicyId> policies, ICurrentUser user)
    : IQueryHandler<GetPolicyByNumberQuery, PolicyDto?>
{
    public async Task<PolicyDto?> Handle(GetPolicyByNumberQuery request, CancellationToken cancellationToken) =>
        (await policies.FirstOrDefaultAsync(
            new PolicyByNumberSpec(request.PolicyNumber.Trim().ToUpperInvariant(), user.CustomerId), cancellationToken))?.ToDto();
}

public sealed record SearchPoliciesQuery(PolicyFilter Filter) : IQuery<PagedResult<PolicyDto>>;

internal sealed class SearchPoliciesHandler(
    IReadRepository<Policy, PolicyId> policies, ICurrentUser user, ILogger<SearchPoliciesHandler> logger)
    : IQueryHandler<SearchPoliciesQuery, PagedResult<PolicyDto>>
{
    public const int MaxPageSize = 100;

    public async Task<PagedResult<PolicyDto>> Handle(SearchPoliciesQuery request, CancellationToken cancellationToken)
    {
        logger.LogDebug("SearchPoliciesHandler handler invoked for customer {CustomerScope}.", user.CustomerId);
        var filter = request.Filter with
        {
            Page = Math.Max(1, request.Filter.Page),
            PageSize = Math.Clamp(request.Filter.PageSize, 1, MaxPageSize),
        };

        if (filter.Page != request.Filter.Page || filter.PageSize != request.Filter.PageSize)
        {
            logger.LogDebug("Policy search paging adjusted from page {RequestedPage} size {RequestedPageSize} to page {Page} size {PageSize}.",
                request.Filter.Page, request.Filter.PageSize, filter.Page, filter.PageSize);
        }

        // Ids, status and dates only: the filter carries no personal data.
        logger.LogDebug(
            "Searching policies (customer scope {CustomerScope}): customer {CustomerId}, product {ProductId}, status {Status}, application {ApplicationId}, " +
            "effective {EffectiveFrom}..{EffectiveTo}, expiration {ExpirationFrom}..{ExpirationTo}, page {Page} size {PageSize}.",
            user.CustomerId, filter.CustomerId, filter.ProductId, filter.Status, filter.ApplicationId,
            filter.EffectiveFrom, filter.EffectiveTo, filter.ExpirationFrom, filter.ExpirationTo, filter.Page, filter.PageSize);

        var total = await policies.CountAsync(new PolicySearchSpec(filter, user.CustomerId, paged: false), cancellationToken);
        var items = await policies.ListAsync(new PolicySearchSpec(filter, user.CustomerId, paged: true), cancellationToken);

        logger.LogInformation("Policy search returned {Count} of {Total} policies (page {Page} size {PageSize}, customer scope {CustomerScope}).",
            items.Count, total, filter.Page, filter.PageSize, user.CustomerId);

        return new PagedResult<PolicyDto>(items.Select(p => p.ToDto()).ToList(), filter.Page, filter.PageSize, total);
    }
}

/// <summary>The policy's audit trail, oldest first. Empty when the policy is not visible to the caller.</summary>
public sealed record GetPolicyHistoryQuery(Guid PolicyId) : IQuery<IReadOnlyList<PolicyHistoryDto>>;

internal sealed class GetPolicyHistoryHandler(IReadRepository<Policy, PolicyId> policies, ICurrentUser user)
    : IQueryHandler<GetPolicyHistoryQuery, IReadOnlyList<PolicyHistoryDto>>
{
    public async Task<IReadOnlyList<PolicyHistoryDto>> Handle(GetPolicyHistoryQuery request, CancellationToken cancellationToken) =>
        (await policies.FirstOrDefaultAsync(new PolicyByIdSpec(new PolicyId(request.PolicyId), user.CustomerId), cancellationToken))?
            .ToDto().History ?? [];
}

public sealed record GetPolicyDocumentsQuery(Guid PolicyId) : IQuery<IReadOnlyList<PolicyDocumentDto>>;

internal sealed class GetPolicyDocumentsHandler(IReadRepository<Policy, PolicyId> policies, ICurrentUser user)
    : IQueryHandler<GetPolicyDocumentsQuery, IReadOnlyList<PolicyDocumentDto>>
{
    public async Task<IReadOnlyList<PolicyDocumentDto>> Handle(GetPolicyDocumentsQuery request, CancellationToken cancellationToken) =>
        (await policies.FirstOrDefaultAsync(new PolicyByIdSpec(new PolicyId(request.PolicyId), user.CustomerId), cancellationToken))?
            .ToDto().Documents ?? [];
}
