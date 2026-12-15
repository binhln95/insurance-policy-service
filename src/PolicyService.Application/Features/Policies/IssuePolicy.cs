using FluentValidation;
using PolicyService.Application.Common.Exceptions;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Application.Common.Messaging;
using PolicyService.Application.Features.Policies.Common;
using PolicyService.Domain.Common;
using PolicyService.Domain.Policies;

namespace PolicyService.Application.Features.Policies;

// ---- API issuance (business document 6.1) -----------------------------------------------------------------------

/// <summary>
/// Issues a policy for an approved application. Idempotent per <see cref="IdempotencyKey"/>; one policy per application.
/// The claimed underwriting approval is checked with Underwriting before anything is written.
/// </summary>
public sealed record IssuePolicyCommand(
    Guid ApplicationId,
    Guid UnderwritingDecisionId,
    Guid CustomerId,
    Guid ProductId,
    DateOnly EffectiveDate,
    DateOnly ExpirationDate,
    decimal PremiumAmount,
    string Currency,
    PaymentFrequency PaymentFrequency,
    IReadOnlyList<CoverageInput> Coverages,
    string IdempotencyKey,
    string? ApplicationNumber = null,
    Guid? QuotationId = null,
    Guid? ProductVersionId = null,
    Guid? PlanId = null,
    PolicyholderInput? Policyholder = null,
    IReadOnlyList<InsuredPartyInput>? InsuredParties = null,
    IReadOnlyList<BeneficiaryInput>? Beneficiaries = null) : ICommand<PolicyDto>;

internal sealed class IssuePolicyValidator : AbstractValidator<IssuePolicyCommand>
{
    public IssuePolicyValidator()
    {
        RuleFor(c => c.ApplicationId).NotEmpty();
        RuleFor(c => c.UnderwritingDecisionId).NotEmpty();
        RuleFor(c => c.CustomerId).NotEmpty();
        RuleFor(c => c.ProductId).NotEmpty();
        RuleFor(c => c.ExpirationDate).GreaterThan(c => c.EffectiveDate).WithMessage("The expiration date must be after the effective date.");
        RuleFor(c => c.PremiumAmount).GreaterThan(0);
        RuleFor(c => c.Currency).NotEmpty().Length(3);
        RuleFor(c => c.IdempotencyKey).NotEmpty().MaximumLength(100);
        RuleFor(c => c.ApplicationNumber).MaximumLength(30);
        RuleFor(c => c.Coverages).NotEmpty();
        RuleForEach(c => c.Coverages).SetValidator(new CoverageInputValidator());
        RuleFor(c => c.Policyholder!).SetValidator(new PolicyholderInputValidator()).When(c => c.Policyholder is not null);
        RuleForEach(c => c.InsuredParties).SetValidator(new InsuredPartyInputValidator());
        RuleForEach(c => c.Beneficiaries).SetValidator(new BeneficiaryInputValidator());
    }
}

internal sealed class IssuePolicyHandler(
    PolicyIssuer issuer,
    IReadRepository<Policy, PolicyId> policies,
    IUnderwritingVerifier underwriting,
    ITenantContext tenant,
    ICurrentUser user,
    IUnitOfWork unitOfWork)
    : ICommandHandler<IssuePolicyCommand, PolicyDto>
{
    public async Task<PolicyDto> Handle(IssuePolicyCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var key = request.IdempotencyKey.Trim();

        // Step 4 (idempotency): the same request again returns the policy it created.
        if (await policies.FirstOrDefaultAsync(new PolicyByIdempotencyKeySpec(key), cancellationToken) is { } previous)
        {
            return previous.ApplicationId == request.ApplicationId
                ? previous.ToDto()
                : throw new ConflictException("policy.idempotency_key_reused", "This idempotency key was already used for another application.");
        }

        // Business document 3.1 step 3: one policy per application.
        if (await issuer.FindByApplicationAsync(request.ApplicationId, cancellationToken) is { } existing)
        {
            throw new ConflictException("policy.already_issued", $"Application {request.ApplicationId} already produced policy {existing.PolicyNumber}.");
        }

        // Step 2: do not trust the payload; ask Underwriting whether this decision approved this application.
        await underwriting.VerifyApprovalAsync(
            new UnderwritingApprovalClaim(request.ApplicationId, request.UnderwritingDecisionId, request.CustomerId, request.ProductId),
            cancellationToken);

        var policy = await issuer.IssueAsync(new PolicyIssuance(
            tenantId, request.CustomerId, request.ProductId, request.ProductVersionId, request.PlanId, request.ApplicationId,
            request.ApplicationNumber, request.QuotationId, request.UnderwritingDecisionId.ToString(),
            new PolicyPeriod(request.EffectiveDate, request.ExpirationDate), new Money(request.PremiumAmount, request.Currency),
            request.PaymentFrequency, issuer.PaymentRequiredFor(request.ProductId),
            (request.Policyholder ?? new PolicyholderInput()).ToDomain(request.CustomerId),
            (request.InsuredParties ?? []).Select(p => p.ToDomain()).ToList(),
            (request.Beneficiaries ?? []).Select(b => b.ToDomain()).ToList(),
            request.Coverages.Select(c => c.ToDomain()).ToList(),
            IssuanceChannel.Api, key, PreviousPolicyId: null, user.UserId), cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return policy.ToDto();
    }
}

// ---- Event issuance (business document 10.2) -------------------------------------------------------------------

/// <summary>
/// Quotation's ApplicationApproved: sent only once Underwriting approved the application, with the priced terms
/// (references and figures, no personal data). Issues the policy unless the application already has one.
/// </summary>
/// <returns>False when the application was already issued (a redelivered or replayed event).</returns>
public sealed record HandleApplicationApprovedCommand(
    Guid ApplicationId,
    string? ApplicationNumber,
    Guid QuotationId,
    Guid CustomerId,
    Guid ProductId,
    Guid? ProductVersionId,
    Guid? PlanId,
    IReadOnlyList<string> CoverageCodes,
    DateOnly? CoverageStartDate,
    DateOnly? CoverageEndDate,
    decimal? TotalPremium,
    string? Currency,
    PaymentFrequency PaymentFrequency,
    string? UnderwritingReference) : ICommand<bool>;

internal sealed class HandleApplicationApprovedHandler(PolicyIssuer issuer, ITenantContext tenant)
    : ICommandHandler<HandleApplicationApprovedCommand, bool>
{
    public const string Actor = "event:quotation";

    public async Task<bool> Handle(HandleApplicationApprovedCommand request, CancellationToken cancellationToken)
    {
        if (await issuer.FindByApplicationAsync(request.ApplicationId, cancellationToken) is not null)
        {
            return false;
        }

        // Validate the business state the event claims before issuing (business document 3.2).
        if (request.CoverageStartDate is not { } start || request.CoverageEndDate is not { } end)
        {
            throw new DomainException("event.invalid", "ApplicationApproved has no coverage period.");
        }

        if (request.TotalPremium is not { } premium)
        {
            throw new DomainException("event.invalid", "ApplicationApproved has no premium.");
        }

        if (request.CoverageCodes.Count == 0)
        {
            throw new DomainException("event.invalid", "ApplicationApproved has no coverages.");
        }

        await issuer.IssueAsync(new PolicyIssuance(
            tenant.RequireTenantId(), request.CustomerId, request.ProductId, request.ProductVersionId, request.PlanId, request.ApplicationId,
            request.ApplicationNumber, request.QuotationId, request.UnderwritingReference,
            new PolicyPeriod(start, end), new Money(premium, request.Currency), request.PaymentFrequency,
            issuer.PaymentRequiredFor(request.ProductId),
            new PolicyholderSnapshot(request.CustomerId), [], [],
            request.CoverageCodes.Select(code => new CoverageDetails(code)).ToList(),
            IssuanceChannel.Event, IdempotencyKey: null, PreviousPolicyId: null, Actor), cancellationToken);

        // The event processor saves, together with its inbox record.
        return true;
    }
}
