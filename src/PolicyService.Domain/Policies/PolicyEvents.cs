using PolicyService.Domain.Common;

namespace PolicyService.Domain.Policies;

// Integration events of the policy (outbox → SNS insurance-<env>-policy-events), business document 11.1. They carry ids,
// numbers, statuses, dates and amounts only: never names, identification numbers or free-text reasons.

public abstract record PolicyEvent(
    Guid PolicyId,
    Guid TenantId,
    string PolicyNumber,
    Guid CustomerId,
    Guid ProductId,
    DateTime OccurredOnUtc)
    : TenantDomainEvent(TenantId, OccurredOnUtc);

/// <summary>A policy was issued. Payment collects the premium when <see cref="PaymentRequired"/>.</summary>
public sealed record PolicyIssuedDomainEvent(
    Guid PolicyId, Guid TenantId, string PolicyNumber, Guid CustomerId, Guid ProductId,
    Guid? ApplicationId, Guid? QuotationId, Guid? PreviousPolicyId, PolicyStatus Status, IssuanceChannel Channel,
    DateOnly EffectiveDate, DateOnly ExpirationDate, decimal PremiumAmount, string Currency, PaymentFrequency PaymentFrequency,
    bool PaymentRequired, IReadOnlyList<string> CoverageCodes, DateTime OccurredOnUtc)
    : PolicyEvent(PolicyId, TenantId, PolicyNumber, CustomerId, ProductId, OccurredOnUtc);

/// <summary>Required payment was recorded; the policy waits for its effective date if that is still ahead.</summary>
public sealed record PolicyPaymentConfirmedDomainEvent(
    Guid PolicyId, Guid TenantId, string PolicyNumber, Guid CustomerId, Guid ProductId,
    string PaymentReference, PolicyStatus Status, DateTime OccurredOnUtc)
    : PolicyEvent(PolicyId, TenantId, PolicyNumber, CustomerId, ProductId, OccurredOnUtc);

public sealed record PolicyActivatedDomainEvent(
    Guid PolicyId, Guid TenantId, string PolicyNumber, Guid CustomerId, Guid ProductId,
    DateOnly EffectiveDate, DateOnly ExpirationDate, DateTime OccurredOnUtc)
    : PolicyEvent(PolicyId, TenantId, PolicyNumber, CustomerId, ProductId, OccurredOnUtc);

/// <summary>Contractual cancellation. Payment evaluates a refund from it (Policy never moves money).</summary>
public sealed record PolicyCancelledDomainEvent(
    Guid PolicyId, Guid TenantId, string PolicyNumber, Guid CustomerId, Guid ProductId,
    PolicyStatus PreviousStatus, DateOnly CancellationEffectiveDate, DateOnly EffectiveDate, DateOnly ExpirationDate,
    decimal PremiumAmount, string Currency, string? Reason, DateTime OccurredOnUtc)
    : PolicyEvent(PolicyId, TenantId, PolicyNumber, CustomerId, ProductId, OccurredOnUtc);

public sealed record PolicySuspendedDomainEvent(
    Guid PolicyId, Guid TenantId, string PolicyNumber, Guid CustomerId, Guid ProductId, string? Reason, DateTime OccurredOnUtc)
    : PolicyEvent(PolicyId, TenantId, PolicyNumber, CustomerId, ProductId, OccurredOnUtc);

public sealed record PolicyReinstatedDomainEvent(
    Guid PolicyId, Guid TenantId, string PolicyNumber, Guid CustomerId, Guid ProductId, string? Reason, DateTime OccurredOnUtc)
    : PolicyEvent(PolicyId, TenantId, PolicyNumber, CustomerId, ProductId, OccurredOnUtc);

public sealed record PolicyLapsedDomainEvent(
    Guid PolicyId, Guid TenantId, string PolicyNumber, Guid CustomerId, Guid ProductId, PolicyStatus PreviousStatus, string? Reason,
    DateTime OccurredOnUtc)
    : PolicyEvent(PolicyId, TenantId, PolicyNumber, CustomerId, ProductId, OccurredOnUtc);

public sealed record PolicyExpiredDomainEvent(
    Guid PolicyId, Guid TenantId, string PolicyNumber, Guid CustomerId, Guid ProductId, DateOnly ExpirationDate, DateTime OccurredOnUtc)
    : PolicyEvent(PolicyId, TenantId, PolicyNumber, CustomerId, ProductId, OccurredOnUtc);

/// <summary>An approved endorsement changed the contract. Lists which parts changed, not the values.</summary>
public sealed record PolicyEndorsedDomainEvent(
    Guid PolicyId, Guid TenantId, string PolicyNumber, Guid CustomerId, Guid ProductId,
    Guid EndorsementId, IReadOnlyList<string> ChangedParts, decimal PremiumAmount, string Currency, DateOnly EndorsementEffectiveDate,
    DateTime OccurredOnUtc)
    : PolicyEvent(PolicyId, TenantId, PolicyNumber, CustomerId, ProductId, OccurredOnUtc);
