using PolicyService.Domain.Endorsements;
using PolicyService.Domain.Policies;
using PolicyService.Domain.Renewals;

namespace PolicyService.Application.Features.Policies.Common;

public sealed record PolicyDto(
    Guid Id,
    Guid TenantId,
    string PolicyNumber,
    Guid CustomerId,
    Guid ProductId,
    Guid? ProductVersionId,
    Guid? PlanId,
    Guid? ApplicationId,
    string? ApplicationNumber,
    Guid? QuotationId,
    string? UnderwritingReference,
    PolicyStatus Status,
    DateOnly EffectiveDate,
    DateOnly ExpirationDate,
    DateTime IssuedAt,
    string? IssuedBy,
    decimal PremiumAmount,
    string Currency,
    PaymentFrequency PaymentFrequency,
    bool PaymentRequired,
    string? PaymentReference,
    DateTime? PaymentConfirmedAt,
    DateTime? ActivatedAt,
    DateTime? SuspendedAt,
    DateTime? CancelledAt,
    DateOnly? CancellationEffectiveDate,
    string? CancellationReason,
    DateTime? TerminatedAt,
    Guid? PreviousPolicyId,
    IssuanceChannel Channel,
    PolicyholderSnapshot Policyholder,
    IReadOnlyList<InsuredPartyDto> InsuredParties,
    IReadOnlyList<BeneficiaryDto> Beneficiaries,
    IReadOnlyList<CoverageDto> Coverages,
    IReadOnlyList<PolicyHistoryDto> History,
    IReadOnlyList<PolicyDocumentDto> Documents);

public sealed record InsuredPartyDto(
    Guid Id, Guid? CustomerId, string FullName, DateOnly? DateOfBirth, string? Gender, string? IdentificationNumber, string Relationship);

public sealed record BeneficiaryDto(Guid Id, string FullName, string Relationship, string? IdentificationNumber, decimal AllocationPercentage);

public sealed record CoverageDto(Guid Id, string CoverageCode, string? CoverageName, decimal? SumInsured, string Currency, decimal? PremiumAmount);

public sealed record PolicyHistoryDto(
    Guid Id, string Action, PolicyStatus? PreviousStatus, PolicyStatus NewStatus, IReadOnlyList<KeyValueDto> Changes, string? Reason,
    string? PerformedBy, DateTime CreatedAt);

public sealed record PolicyDocumentDto(
    Guid Id, Guid PolicyId, string DocumentType, int DocumentVersion, string StorageKey, string FileName, DateTime GeneratedAt, DateTime CreatedAt);

public sealed record KeyValueDto(string Key, string Value);

public sealed record EndorsementDto(
    Guid Id,
    string EndorsementNumber,
    Guid PolicyId,
    string PolicyNumber,
    EndorsementType EndorsementType,
    EndorsementStatus Status,
    string Reason,
    DateOnly EffectiveDate,
    EndorsementChanges PreviousValues,
    EndorsementChanges NewValues,
    string? RequestedBy,
    DateTime RequestedAt,
    string? DecidedBy,
    DateTime? ApprovedAt,
    DateTime? RejectedAt,
    string? RejectionReason);

public sealed record RenewalDto(
    Guid Id,
    Guid PolicyId,
    string PolicyNumber,
    RenewalStatus Status,
    DateOnly EffectiveDate,
    DateOnly ExpirationDate,
    decimal PremiumAmount,
    string Currency,
    string? RequestedBy,
    DateTime OfferedAt,
    string? DecidedBy,
    DateTime? DecidedAt,
    string? DeclineReason,
    Guid? RenewedPolicyId,
    string? RenewedPolicyNumber);

public static class PolicyMappings
{
    public static PolicyDto ToDto(this Policy p) => new(
        p.Id.Value, p.TenantId, p.PolicyNumber, p.CustomerId, p.ProductId, p.ProductVersionId, p.PlanId, p.ApplicationId, p.ApplicationNumber,
        p.QuotationId, p.UnderwritingReference, p.Status, p.EffectiveDate, p.ExpirationDate, p.IssuedAt, p.IssuedBy, p.PremiumAmount,
        p.Currency, p.PaymentFrequency, p.PaymentRequired, p.PaymentReference, p.PaymentConfirmedAt, p.ActivatedAt, p.SuspendedAt,
        p.CancelledAt, p.CancellationEffectiveDate, p.CancellationReason, p.TerminatedAt, p.PreviousPolicyId, p.Channel, p.Policyholder,
        p.InsuredParties.Select(i => new InsuredPartyDto(i.Id, i.CustomerId, i.FullName, i.DateOfBirth, i.Gender, i.IdentificationNumber, i.Relationship)).ToList(),
        p.Beneficiaries.Select(b => new BeneficiaryDto(b.Id, b.FullName, b.Relationship, b.IdentificationNumber, b.AllocationPercentage)).ToList(),
        p.Coverages.Select(c => new CoverageDto(c.Id, c.CoverageCode, c.CoverageName, c.SumInsured, c.Currency, c.PremiumAmount)).ToList(),
        p.History.OrderBy(h => h.CreatedAt).ThenBy(h => h.Id).Select(h => h.ToDto()).ToList(),
        p.Documents.OrderBy(d => d.DocumentType).ThenBy(d => d.DocumentVersion).Select(d => d.ToDto(p.Id.Value)).ToList());

    public static PolicyHistoryDto ToDto(this PolicyHistoryEntry h) => new(
        h.Id, h.Action, h.PreviousStatus, h.NewStatus, h.Changes.Select(c => new KeyValueDto(c.Key, c.Value)).ToList(), h.Reason,
        h.PerformedBy, h.CreatedAt);

    public static PolicyDocumentDto ToDto(this PolicyDocument d, Guid policyId) =>
        new(d.Id, policyId, d.DocumentType, d.DocumentVersion, d.StorageKey, d.FileName, d.GeneratedAt, d.CreatedAt);

    public static EndorsementDto ToDto(this PolicyEndorsement e) => new(
        e.Id.Value, e.EndorsementNumber, e.PolicyId, e.PolicyNumber, e.EndorsementType, e.Status, e.Reason, e.EffectiveDate, e.PreviousValues,
        e.NewValues, e.RequestedBy, e.RequestedAt, e.DecidedBy, e.ApprovedAt, e.RejectedAt, e.RejectionReason);

    public static RenewalDto ToDto(this PolicyRenewal r) => new(
        r.Id.Value, r.PolicyId, r.PolicyNumber, r.Status, r.EffectiveDate, r.ExpirationDate, r.PremiumAmount, r.Currency, r.RequestedBy,
        r.OfferedAt, r.DecidedBy, r.DecidedAt, r.DeclineReason, r.RenewedPolicyId, r.RenewedPolicyNumber);
}
