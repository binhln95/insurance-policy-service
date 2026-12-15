using PolicyService.Application.Features.Endorsements;
using PolicyService.Application.Features.Policies;
using PolicyService.Application.Features.Policies.Common;
using PolicyService.Application.Features.Renewals;
using PolicyService.Domain.Endorsements;
using PolicyService.Domain.Policies;

namespace PolicyService.Api.GraphQL.Types;

// One input per mutation (business document 9.2): explicit business commands, never a generic "update policy".

public sealed record IssuePolicyInput(
    Guid ApplicationId,
    Guid UnderwritingDecisionId,
    Guid CustomerId,
    Guid ProductId,
    DateOnly EffectiveDate,
    DateOnly ExpirationDate,
    decimal PremiumAmount,
    string Currency,
    IReadOnlyList<CoverageInput> Coverages,
    string IdempotencyKey,
    PaymentFrequency PaymentFrequency = PaymentFrequency.Annual,
    string? ApplicationNumber = null,
    Guid? QuotationId = null,
    Guid? ProductVersionId = null,
    Guid? PlanId = null,
    PolicyholderInput? Policyholder = null,
    IReadOnlyList<InsuredPartyInput>? InsuredParties = null,
    IReadOnlyList<BeneficiaryInput>? Beneficiaries = null)
{
    public IssuePolicyCommand ToCommand() => new(
        ApplicationId, UnderwritingDecisionId, CustomerId, ProductId, EffectiveDate, ExpirationDate, PremiumAmount, Currency, PaymentFrequency,
        Coverages, IdempotencyKey, ApplicationNumber, QuotationId, ProductVersionId, PlanId, Policyholder, InsuredParties, Beneficiaries);
}

public sealed record ActivatePolicyInput(Guid PolicyId, string? PaymentReference = null)
{
    public ActivatePolicyCommand ToCommand() => new(PolicyId, PaymentReference);
}

public sealed record CancelPolicyInput(Guid PolicyId, string CancellationReason, DateOnly EffectiveDate)
{
    public CancelPolicyCommand ToCommand() => new(PolicyId, CancellationReason, EffectiveDate);
}

public sealed record SuspendPolicyInput(Guid PolicyId, string Reason)
{
    public SuspendPolicyCommand ToCommand() => new(PolicyId, Reason);
}

public sealed record ReinstatePolicyInput(Guid PolicyId, string Reason)
{
    public ReinstatePolicyCommand ToCommand() => new(PolicyId, Reason);
}

public sealed record AddPolicyDocumentInput(Guid PolicyId, string DocumentType, string StorageKey, string FileName, DateTime? GeneratedAt = null)
{
    public AddPolicyDocumentCommand ToCommand() => new(PolicyId, DocumentType, StorageKey, FileName, GeneratedAt);
}

public sealed record CreateEndorsementInput(
    Guid PolicyId, EndorsementType EndorsementType, DateOnly EffectiveDate, string Reason, EndorsementChangesInput Changes)
{
    public CreateEndorsementCommand ToCommand() => new(PolicyId, EndorsementType, EffectiveDate, Reason, Changes);
}

public sealed record ApproveEndorsementInput(Guid EndorsementId)
{
    public ApproveEndorsementCommand ToCommand() => new(EndorsementId);
}

public sealed record RejectEndorsementInput(Guid EndorsementId, string Reason)
{
    public RejectEndorsementCommand ToCommand() => new(EndorsementId, Reason);
}

public sealed record CreateRenewalInput(Guid PolicyId, decimal? PremiumAmount = null, DateOnly? EffectiveDate = null, DateOnly? ExpirationDate = null)
{
    public CreateRenewalCommand ToCommand() => new(PolicyId, PremiumAmount, EffectiveDate, ExpirationDate);
}

public sealed record ApproveRenewalInput(Guid RenewalId)
{
    public ApproveRenewalCommand ToCommand() => new(RenewalId);
}

public sealed record DeclineRenewalInput(Guid RenewalId, string Reason)
{
    public DeclineRenewalCommand ToCommand() => new(RenewalId, Reason);
}

public sealed record PolicyFilterInput(
    Guid? CustomerId = null,
    Guid? ProductId = null,
    PolicyStatus? Status = null,
    Guid? ApplicationId = null,
    DateOnly? EffectiveFrom = null,
    DateOnly? EffectiveTo = null,
    DateOnly? ExpirationFrom = null,
    DateOnly? ExpirationTo = null);

public sealed record PaginationInput(int Page = 1, int PageSize = 20);
