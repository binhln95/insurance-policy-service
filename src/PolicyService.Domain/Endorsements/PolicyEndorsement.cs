using PolicyService.Domain.Common;
using PolicyService.Domain.Policies;

namespace PolicyService.Domain.Endorsements;

public readonly record struct EndorsementId(Guid Value)
{
    public static EndorsementId New() => new(Uuid7.NewGuid());

    public override string ToString() => Value.ToString();
}

/// <summary>Business document 4.6 examples. <see cref="Correction"/> may change any part.</summary>
public enum EndorsementType
{
    PolicyholderDetailsChange,
    BeneficiaryChange,
    InsuredPartyChange,
    CoverageChange,
    PremiumAdjustment,
    Correction,
}

public enum EndorsementStatus
{
    PendingApproval,
    Approved,
    Rejected,
}

/// <summary>
/// The parts of a contract an endorsement replaces. A null part is left unchanged; a list replaces the whole list.
/// Stored twice on the endorsement: the requested values and the policy's values at request time.
/// </summary>
public sealed record EndorsementChanges(
    PolicyholderSnapshot? Policyholder = null,
    IReadOnlyList<InsuredPartyDetails>? InsuredParties = null,
    IReadOnlyList<BeneficiaryDetails>? Beneficiaries = null,
    IReadOnlyList<CoverageDetails>? Coverages = null,
    decimal? PremiumAmount = null)
{
    public bool IsEmpty => Policyholder is null && InsuredParties is null && Beneficiaries is null && Coverages is null && PremiumAmount is null;

    /// <summary>Each type changes the parts it names (coverage and insured-party changes may also adjust the premium).</summary>
    internal void EnsureMatches(EndorsementType type)
    {
        var ok = type switch
        {
            EndorsementType.PolicyholderDetailsChange => Policyholder is not null && InsuredParties is null && Beneficiaries is null && Coverages is null && PremiumAmount is null,
            EndorsementType.BeneficiaryChange => Beneficiaries is not null && Policyholder is null && InsuredParties is null && Coverages is null && PremiumAmount is null,
            EndorsementType.InsuredPartyChange => InsuredParties is not null && Policyholder is null && Beneficiaries is null && Coverages is null,
            EndorsementType.CoverageChange => Coverages is not null && Policyholder is null && InsuredParties is null && Beneficiaries is null,
            EndorsementType.PremiumAdjustment => PremiumAmount is not null && Policyholder is null && InsuredParties is null && Beneficiaries is null && Coverages is null,
            EndorsementType.Correction => !IsEmpty,
            _ => false,
        };

        if (!ok)
        {
            throw new DomainException("endorsement.changes_mismatch",
                $"The changes do not match a {TypeName(type)} endorsement.");
        }
    }

    internal static string TypeName(EndorsementType type) =>
        string.Concat(type.ToString().Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + c : char.ToUpperInvariant(c).ToString()));
}

/// <summary>
/// A controlled change to an issued policy (business document 4.6, 6.5): requested, then approved (and applied to the
/// policy in the same transaction) or rejected. A separate aggregate: it has its own lifecycle and approver.
/// </summary>
/// <remarks>
/// Baseline effective-time rule: an approved change is applied at approval and records its effective date; future-dated
/// application is not implemented. A policy has at most one endorsement pending at a time, so PreviousValues stay true.
/// The approver must not be the requester (four-eyes).
/// </remarks>
public sealed class PolicyEndorsement : AggregateRoot<EndorsementId>
{
    private PolicyEndorsement()
    {
    }

    private PolicyEndorsement(EndorsementId id) : base(id)
    {
    }

    public Guid TenantId { get; private set; }

    /// <summary>Unique, e.g. END-2026-000001.</summary>
    public string EndorsementNumber { get; private set; } = null!;

    public Guid PolicyId { get; private set; }

    public string PolicyNumber { get; private set; } = null!;

    public Guid CustomerId { get; private set; }

    public EndorsementType EndorsementType { get; private set; }

    public EndorsementStatus Status { get; private set; }

    public string Reason { get; private set; } = null!;

    public DateOnly EffectiveDate { get; private set; }

    public EndorsementChanges PreviousValues { get; private set; } = null!;

    public EndorsementChanges NewValues { get; private set; } = null!;

    public string? RequestedBy { get; private set; }

    public DateTime RequestedAt { get; private set; }

    public string? DecidedBy { get; private set; }

    public DateTime? ApprovedAt { get; private set; }

    public DateTime? RejectedAt { get; private set; }

    public string? RejectionReason { get; private set; }

    public static PolicyEndorsement Request(
        Policy policy, string endorsementNumber, EndorsementType type, EndorsementChanges changes, DateOnly effectiveDate,
        string reason, string? requestedBy, DateTime utcNow)
    {
        Guard.Utc(utcNow, nameof(utcNow));
        changes.EnsureMatches(type);
        policy.EnsureEndorsable(changes, effectiveDate);

        var endorsement = new PolicyEndorsement(EndorsementId.New())
        {
            TenantId = policy.TenantId,
            EndorsementNumber = Guard.NotEmpty(endorsementNumber, "endorsement.number_required", "Endorsement number", 50),
            PolicyId = policy.Id.Value,
            PolicyNumber = policy.PolicyNumber,
            CustomerId = policy.CustomerId,
            EndorsementType = type,
            Status = EndorsementStatus.PendingApproval,
            Reason = Guard.NotEmpty(reason, "endorsement.reason_required", "Reason", 1000),
            EffectiveDate = effectiveDate,
            PreviousValues = policy.CurrentValuesFor(changes),
            NewValues = changes,
            RequestedBy = requestedBy,
            RequestedAt = utcNow,
        };

        endorsement.RaiseDomainEvent(new PolicyEndorsementCreatedDomainEvent(
            endorsement.Id.Value, endorsement.TenantId, endorsement.EndorsementNumber, endorsement.PolicyId, endorsement.PolicyNumber,
            endorsement.CustomerId, type, effectiveDate, utcNow));
        return endorsement;
    }

    /// <summary>Approves and applies the change to <paramref name="policy"/>.</summary>
    public void Approve(Policy policy, string? approvedBy, DateTime utcNow)
    {
        EnsurePending();
        if (policy.Id.Value != PolicyId)
        {
            throw new ArgumentException("The endorsement belongs to another policy.", nameof(policy));
        }

        if (approvedBy is not null && approvedBy == RequestedBy)
        {
            throw new DomainException("endorsement.self_approval", "An endorsement must be approved by someone other than its requester.");
        }

        policy.ApplyEndorsement(Id.Value, EndorsementNumber, NewValues, EffectiveDate, Reason, approvedBy, utcNow);
        Status = EndorsementStatus.Approved;
        DecidedBy = approvedBy;
        ApprovedAt = utcNow;
        RaiseDomainEvent(new PolicyEndorsementApprovedDomainEvent(
            Id.Value, TenantId, EndorsementNumber, PolicyId, PolicyNumber, CustomerId, EndorsementType, EffectiveDate, utcNow));
    }

    public void Reject(string reason, string? rejectedBy, DateTime utcNow)
    {
        EnsurePending();
        RejectionReason = Guard.NotEmpty(reason, "endorsement.reason_required", "Rejection reason", 1000);
        Status = EndorsementStatus.Rejected;
        DecidedBy = rejectedBy;
        RejectedAt = utcNow;
        RaiseDomainEvent(new PolicyEndorsementRejectedDomainEvent(
            Id.Value, TenantId, EndorsementNumber, PolicyId, PolicyNumber, CustomerId, EndorsementType, utcNow));
    }

    private void EnsurePending()
    {
        if (Status != EndorsementStatus.PendingApproval)
        {
            throw new DomainException("endorsement.already_decided", $"The endorsement was already {Status.ToString().ToUpperInvariant()}.");
        }
    }
}

public abstract record EndorsementEvent(
    Guid EndorsementId, Guid TenantId, string EndorsementNumber, Guid PolicyId, string PolicyNumber, Guid CustomerId,
    EndorsementType EndorsementType, DateTime OccurredOnUtc)
    : TenantDomainEvent(TenantId, OccurredOnUtc);

public sealed record PolicyEndorsementCreatedDomainEvent(
    Guid EndorsementId, Guid TenantId, string EndorsementNumber, Guid PolicyId, string PolicyNumber, Guid CustomerId,
    EndorsementType EndorsementType, DateOnly EffectiveDate, DateTime OccurredOnUtc)
    : EndorsementEvent(EndorsementId, TenantId, EndorsementNumber, PolicyId, PolicyNumber, CustomerId, EndorsementType, OccurredOnUtc);

public sealed record PolicyEndorsementApprovedDomainEvent(
    Guid EndorsementId, Guid TenantId, string EndorsementNumber, Guid PolicyId, string PolicyNumber, Guid CustomerId,
    EndorsementType EndorsementType, DateOnly EffectiveDate, DateTime OccurredOnUtc)
    : EndorsementEvent(EndorsementId, TenantId, EndorsementNumber, PolicyId, PolicyNumber, CustomerId, EndorsementType, OccurredOnUtc);

public sealed record PolicyEndorsementRejectedDomainEvent(
    Guid EndorsementId, Guid TenantId, string EndorsementNumber, Guid PolicyId, string PolicyNumber, Guid CustomerId,
    EndorsementType EndorsementType, DateTime OccurredOnUtc)
    : EndorsementEvent(EndorsementId, TenantId, EndorsementNumber, PolicyId, PolicyNumber, CustomerId, EndorsementType, OccurredOnUtc);
