using PolicyService.Domain.Common;
using PolicyService.Domain.Policies;

namespace PolicyService.Domain.Renewals;

public readonly record struct RenewalId(Guid Value)
{
    public static RenewalId New() => new(Uuid7.NewGuid());

    public override string ToString() => Value.ToString();
}

public enum RenewalStatus
{
    /// <summary>Renewal offer created, waiting for acceptance/approval.</summary>
    Offered,

    /// <summary>The renewal policy was issued (<see cref="PolicyRenewal.RenewedPolicyId"/>).</summary>
    Completed,

    Declined,
}

/// <summary>
/// Continuing a policy for a following period (business document 4.7, 6.6). Baseline: a renewal offer on an active (or
/// just expired) policy; approving it issues a NEW policy linked to the previous one by <c>previousPolicyId</c>, with the
/// previous contract's snapshots and the offered period and premium. A policy is renewed at most once.
/// </summary>
/// <remarks>
/// Premium recalculation and re-underwriting are outside this service: the offered premium is given by the caller
/// (default: the current premium). Customer acceptance is represented by the approval.
/// </remarks>
public sealed class PolicyRenewal : AggregateRoot<RenewalId>
{
    private PolicyRenewal()
    {
    }

    private PolicyRenewal(RenewalId id) : base(id)
    {
    }

    public Guid TenantId { get; private set; }

    public Guid PolicyId { get; private set; }

    public string PolicyNumber { get; private set; } = null!;

    public Guid CustomerId { get; private set; }

    public Guid ProductId { get; private set; }

    public RenewalStatus Status { get; private set; }

    public DateOnly EffectiveDate { get; private set; }

    public DateOnly ExpirationDate { get; private set; }

    public decimal PremiumAmount { get; private set; }

    public string Currency { get; private set; } = null!;

    public string? RequestedBy { get; private set; }

    public DateTime OfferedAt { get; private set; }

    public string? DecidedBy { get; private set; }

    public DateTime? DecidedAt { get; private set; }

    public string? DeclineReason { get; private set; }

    public Guid? RenewedPolicyId { get; private set; }

    public string? RenewedPolicyNumber { get; private set; }

    /// <summary>
    /// Offers to renew <paramref name="policy"/>. Default period: the day after it expires, for the same length; default
    /// premium: the current one.
    /// </summary>
    public static PolicyRenewal Offer(
        Policy policy, decimal? premiumAmount, DateOnly? effectiveDate, DateOnly? expirationDate, string? requestedBy, DateTime utcNow)
    {
        Guard.Utc(utcNow, nameof(utcNow));
        if (policy.Status is not (PolicyStatus.Active or PolicyStatus.Expired))
        {
            throw new DomainException("renewal.not_eligible", $"Only an active or expired policy can be renewed; this one is {Policy.Describe(policy.Status)}.");
        }

        var start = effectiveDate ?? policy.ExpirationDate.AddDays(1);
        if (start <= policy.EffectiveDate)
        {
            throw new DomainException("renewal.period_invalid", "The renewal must start after the current policy started.");
        }

        var termDays = policy.ExpirationDate.DayNumber - policy.EffectiveDate.DayNumber;
        var period = new PolicyPeriod(start, expirationDate ?? start.AddDays(termDays));
        var premium = new Money(premiumAmount ?? policy.PremiumAmount, policy.Currency);
        if (premium.Amount <= 0)
        {
            throw new DomainException("policy.premium_invalid", "The premium must be greater than zero.");
        }

        var renewal = new PolicyRenewal(RenewalId.New())
        {
            TenantId = policy.TenantId,
            PolicyId = policy.Id.Value,
            PolicyNumber = policy.PolicyNumber,
            CustomerId = policy.CustomerId,
            ProductId = policy.ProductId,
            Status = RenewalStatus.Offered,
            EffectiveDate = period.EffectiveDate,
            ExpirationDate = period.ExpirationDate,
            PremiumAmount = premium.Amount,
            Currency = premium.Currency,
            RequestedBy = requestedBy,
            OfferedAt = utcNow,
        };

        renewal.RaiseDomainEvent(new PolicyRenewalCreatedDomainEvent(
            renewal.Id.Value, renewal.TenantId, renewal.PolicyId, renewal.PolicyNumber, renewal.CustomerId, renewal.ProductId,
            renewal.EffectiveDate, renewal.ExpirationDate, renewal.PremiumAmount, renewal.Currency, utcNow));
        return renewal;
    }

    /// <summary>The terms of the renewal policy: the previous contract's snapshots with the offered period and premium.</summary>
    public PolicyIssuance IssuanceFor(Policy previous, bool paymentRequired, string? issuedBy)
    {
        EnsureOffered();
        if (previous.Id.Value != PolicyId)
        {
            throw new ArgumentException("The renewal belongs to another policy.", nameof(previous));
        }

        if (previous.Status is not (PolicyStatus.Active or PolicyStatus.Expired))
        {
            throw new DomainException("renewal.not_eligible", $"The policy is now {Policy.Describe(previous.Status)} and can no longer be renewed.");
        }

        return new PolicyIssuance(
            TenantId, CustomerId, ProductId, previous.ProductVersionId, previous.PlanId,
            ApplicationId: null, ApplicationNumber: null, previous.QuotationId, previous.UnderwritingReference,
            new PolicyPeriod(EffectiveDate, ExpirationDate), new Money(PremiumAmount, Currency), previous.PaymentFrequency, paymentRequired,
            previous.Policyholder,
            previous.InsuredParties.Select(p => p.ToDetails()).ToList(),
            previous.Beneficiaries.Select(b => b.ToDetails()).ToList(),
            previous.Coverages.Select(c => c.ToDetails()).ToList(),
            IssuanceChannel.Renewal, IdempotencyKey: null, previous.Id.Value, issuedBy);
    }

    public void Complete(Policy renewedPolicy, string? approvedBy, DateTime utcNow)
    {
        EnsureOffered();
        Status = RenewalStatus.Completed;
        DecidedBy = approvedBy;
        DecidedAt = utcNow;
        RenewedPolicyId = renewedPolicy.Id.Value;
        RenewedPolicyNumber = renewedPolicy.PolicyNumber;
        RaiseDomainEvent(new PolicyRenewedDomainEvent(
            Id.Value, TenantId, PolicyId, PolicyNumber, CustomerId, ProductId, renewedPolicy.Id.Value, renewedPolicy.PolicyNumber,
            EffectiveDate, ExpirationDate, PremiumAmount, Currency, utcNow));
    }

    public void Decline(string reason, string? declinedBy, DateTime utcNow)
    {
        EnsureOffered();
        DeclineReason = Guard.NotEmpty(reason, "renewal.reason_required", "Decline reason", 1000);
        Status = RenewalStatus.Declined;
        DecidedBy = declinedBy;
        DecidedAt = utcNow;
    }

    private void EnsureOffered()
    {
        if (Status != RenewalStatus.Offered)
        {
            throw new DomainException("renewal.already_decided", $"The renewal is already {Status.ToString().ToUpperInvariant()}.");
        }
    }
}

public sealed record PolicyRenewalCreatedDomainEvent(
    Guid RenewalId, Guid TenantId, Guid PolicyId, string PolicyNumber, Guid CustomerId, Guid ProductId,
    DateOnly EffectiveDate, DateOnly ExpirationDate, decimal PremiumAmount, string Currency, DateTime OccurredOnUtc)
    : TenantDomainEvent(TenantId, OccurredOnUtc);

public sealed record PolicyRenewedDomainEvent(
    Guid RenewalId, Guid TenantId, Guid PolicyId, string PolicyNumber, Guid CustomerId, Guid ProductId,
    Guid RenewedPolicyId, string RenewedPolicyNumber, DateOnly EffectiveDate, DateOnly ExpirationDate, decimal PremiumAmount,
    string Currency, DateTime OccurredOnUtc)
    : TenantDomainEvent(TenantId, OccurredOnUtc);
