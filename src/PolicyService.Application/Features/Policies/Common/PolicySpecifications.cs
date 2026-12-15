using PolicyService.Application.Common.Exceptions;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Application.Common.Specifications;
using PolicyService.Domain.Endorsements;
using PolicyService.Domain.Policies;
using PolicyService.Domain.Renewals;

namespace PolicyService.Application.Features.Policies.Common;

// Every read spec takes the caller's customer id (customer tokens): such a caller only ever sees their own policies.

internal sealed class PolicyByIdSpec : Specification<Policy>
{
    public PolicyByIdSpec(PolicyId id, Guid? customerId) : base(p => p.Id == id)
    {
        if (customerId is { } customer)
        {
            Where(p => p.CustomerId == customer);
        }
    }
}

internal sealed class PolicyByNumberSpec : Specification<Policy>
{
    public PolicyByNumberSpec(string policyNumber, Guid? customerId) : base(p => p.PolicyNumber == policyNumber)
    {
        if (customerId is { } customer)
        {
            Where(p => p.CustomerId == customer);
        }
    }
}

internal sealed class PolicyByApplicationSpec(Guid applicationId) : Specification<Policy>(p => p.ApplicationId == applicationId);

internal sealed class PolicyByIdempotencyKeySpec(string key) : Specification<Policy>(p => p.IdempotencyKey == key);

/// <summary>Search (business document 6.2), newest issuance first.</summary>
internal sealed class PolicySearchSpec : Specification<Policy>
{
    public PolicySearchSpec(PolicyFilter filter, Guid? callerCustomerId, bool paged)
    {
        if (callerCustomerId is { } own)
        {
            Where(p => p.CustomerId == own);
        }

        if (filter.CustomerId is { } customer)
        {
            Where(p => p.CustomerId == customer);
        }

        if (filter.ProductId is { } product)
        {
            Where(p => p.ProductId == product);
        }

        if (filter.Status is { } status)
        {
            Where(p => p.Status == status);
        }

        if (filter.ApplicationId is { } application)
        {
            Where(p => p.ApplicationId == application);
        }

        if (filter.EffectiveFrom is { } effectiveFrom)
        {
            Where(p => p.EffectiveDate >= effectiveFrom);
        }

        if (filter.EffectiveTo is { } effectiveTo)
        {
            Where(p => p.EffectiveDate <= effectiveTo);
        }

        if (filter.ExpirationFrom is { } expirationFrom)
        {
            Where(p => p.ExpirationDate >= expirationFrom);
        }

        if (filter.ExpirationTo is { } expirationTo)
        {
            Where(p => p.ExpirationDate <= expirationTo);
        }

        AddOrderByDescending(p => p.IssuedAt);
        AddOrderByDescending(p => p.Id);
        ApplyNoTracking();
        if (paged)
        {
            ApplyPaging(filter.Page, filter.PageSize);
        }
    }
}

internal sealed class EndorsementsOfPolicySpec : Specification<PolicyEndorsement>
{
    public EndorsementsOfPolicySpec(Guid policyId, Guid? customerId) : base(e => e.PolicyId == policyId)
    {
        if (customerId is { } customer)
        {
            Where(e => e.CustomerId == customer);
        }

        AddOrderByDescending(e => e.RequestedAt);
        ApplyNoTracking();
    }
}

internal sealed class EndorsementByIdSpec : Specification<PolicyEndorsement>
{
    public EndorsementByIdSpec(EndorsementId id, Guid? customerId) : base(e => e.Id == id)
    {
        if (customerId is { } customer)
        {
            Where(e => e.CustomerId == customer);
        }
    }
}

internal sealed class RenewalsOfPolicySpec : Specification<PolicyRenewal>
{
    public RenewalsOfPolicySpec(Guid policyId, Guid? customerId) : base(r => r.PolicyId == policyId)
    {
        if (customerId is { } customer)
        {
            Where(r => r.CustomerId == customer);
        }

        AddOrderByDescending(r => r.OfferedAt);
        ApplyNoTracking();
    }
}

internal static class RepositoryExtensions
{
    public static async Task<Policy> LoadAsync(this IReadRepository<Policy, PolicyId> policies, Guid id, CancellationToken cancellationToken) =>
        await policies.GetByIdAsync(new PolicyId(id), cancellationToken) ?? throw new NotFoundException("Policy", id);

    public static async Task<PolicyEndorsement> LoadAsync(
        this IReadRepository<PolicyEndorsement, EndorsementId> endorsements, Guid id, CancellationToken cancellationToken) =>
        await endorsements.GetByIdAsync(new EndorsementId(id), cancellationToken) ?? throw new NotFoundException("PolicyEndorsement", id);

    public static async Task<PolicyRenewal> LoadAsync(
        this IReadRepository<PolicyRenewal, RenewalId> renewals, Guid id, CancellationToken cancellationToken) =>
        await renewals.GetByIdAsync(new RenewalId(id), cancellationToken) ?? throw new NotFoundException("PolicyRenewal", id);
}
