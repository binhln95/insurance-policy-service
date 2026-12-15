using FluentValidation;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Application.Common.Messaging;
using PolicyService.Application.Features.Policies.Common;
using PolicyService.Domain.Endorsements;
using PolicyService.Domain.Policies;

namespace PolicyService.Application.Features.Endorsements;

// Business document 6.5: request → validate → approve or reject → apply → history → event.

public sealed record CreateEndorsementCommand(
    Guid PolicyId, EndorsementType EndorsementType, DateOnly EffectiveDate, string Reason, EndorsementChangesInput Changes)
    : ICommand<EndorsementDto>;

internal sealed class CreateEndorsementValidator : AbstractValidator<CreateEndorsementCommand>
{
    public CreateEndorsementValidator()
    {
        RuleFor(c => c.PolicyId).NotEmpty();
        RuleFor(c => c.Reason).NotEmpty().MaximumLength(1000);
        RuleFor(c => c.Changes).NotNull();
        RuleFor(c => c.Changes.Policyholder!).SetValidator(new PolicyholderInputValidator()).When(c => c.Changes?.Policyholder is not null);
        RuleForEach(c => c.Changes.InsuredParties).SetValidator(new InsuredPartyInputValidator()).When(c => c.Changes is not null);
        RuleForEach(c => c.Changes.Beneficiaries).SetValidator(new BeneficiaryInputValidator()).When(c => c.Changes is not null);
        RuleForEach(c => c.Changes.Coverages).SetValidator(new CoverageInputValidator()).When(c => c.Changes is not null);
        RuleFor(c => c.Changes.PremiumAmount).GreaterThan(0).When(c => c.Changes is not null);
    }
}

internal sealed class CreateEndorsementHandler(
    IReadRepository<Policy, PolicyId> policies,
    IRepository<PolicyEndorsement, EndorsementId> endorsements,
    IPolicyNumberGenerator numbers,
    ICurrentUser user,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<CreateEndorsementCommand, EndorsementDto>
{
    public async Task<EndorsementDto> Handle(CreateEndorsementCommand request, CancellationToken cancellationToken)
    {
        var policy = await policies.LoadAsync(request.PolicyId, cancellationToken);
        var now = clock.UtcNow;
        var endorsement = PolicyEndorsement.Request(
            policy, await numbers.NextEndorsementNumberAsync(now, cancellationToken), request.EndorsementType,
            request.Changes.ToDomain(policy.CustomerId), request.EffectiveDate, request.Reason, user.UserId, now);

        endorsements.Add(endorsement);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return endorsement.ToDto();
    }
}

/// <summary>Approves a pending endorsement and applies it to the policy, in one transaction. Not by its requester.</summary>
public sealed record ApproveEndorsementCommand(Guid EndorsementId) : ICommand<EndorsementDto>;

internal sealed class ApproveEndorsementHandler(
    IRepository<Policy, PolicyId> policies,
    IRepository<PolicyEndorsement, EndorsementId> endorsements,
    ICurrentUser user,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<ApproveEndorsementCommand, EndorsementDto>
{
    public async Task<EndorsementDto> Handle(ApproveEndorsementCommand request, CancellationToken cancellationToken)
    {
        var endorsement = await endorsements.LoadAsync(request.EndorsementId, cancellationToken);
        var policy = await policies.LoadAsync(endorsement.PolicyId, cancellationToken);
        endorsement.Approve(policy, user.UserId, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return endorsement.ToDto();
    }
}

public sealed record RejectEndorsementCommand(Guid EndorsementId, string Reason) : ICommand<EndorsementDto>;

internal sealed class RejectEndorsementValidator : AbstractValidator<RejectEndorsementCommand>
{
    public RejectEndorsementValidator()
    {
        RuleFor(c => c.EndorsementId).NotEmpty();
        RuleFor(c => c.Reason).NotEmpty().MaximumLength(1000);
    }
}

internal sealed class RejectEndorsementHandler(
    IRepository<PolicyEndorsement, EndorsementId> endorsements, ICurrentUser user, IDateTimeProvider clock, IUnitOfWork unitOfWork)
    : ICommandHandler<RejectEndorsementCommand, EndorsementDto>
{
    public async Task<EndorsementDto> Handle(RejectEndorsementCommand request, CancellationToken cancellationToken)
    {
        var endorsement = await endorsements.LoadAsync(request.EndorsementId, cancellationToken);
        endorsement.Reject(request.Reason, user.UserId, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return endorsement.ToDto();
    }
}

/// <summary>A policy's endorsements, newest first.</summary>
public sealed record GetPolicyEndorsementsQuery(Guid PolicyId) : IQuery<IReadOnlyList<EndorsementDto>>;

internal sealed class GetPolicyEndorsementsHandler(IReadRepository<PolicyEndorsement, EndorsementId> endorsements, ICurrentUser user)
    : IQueryHandler<GetPolicyEndorsementsQuery, IReadOnlyList<EndorsementDto>>
{
    public async Task<IReadOnlyList<EndorsementDto>> Handle(GetPolicyEndorsementsQuery request, CancellationToken cancellationToken) =>
        (await endorsements.ListAsync(new EndorsementsOfPolicySpec(request.PolicyId, user.CustomerId), cancellationToken))
            .Select(e => e.ToDto()).ToList();
}

public sealed record GetEndorsementQuery(Guid Id) : IQuery<EndorsementDto?>;

internal sealed class GetEndorsementHandler(IReadRepository<PolicyEndorsement, EndorsementId> endorsements, ICurrentUser user)
    : IQueryHandler<GetEndorsementQuery, EndorsementDto?>
{
    public async Task<EndorsementDto?> Handle(GetEndorsementQuery request, CancellationToken cancellationToken) =>
        (await endorsements.FirstOrDefaultAsync(new EndorsementByIdSpec(new EndorsementId(request.Id), user.CustomerId), cancellationToken))?.ToDto();
}
