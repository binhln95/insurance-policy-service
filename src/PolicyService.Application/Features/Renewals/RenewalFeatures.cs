using FluentValidation;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Application.Common.Messaging;
using PolicyService.Application.Features.Policies.Common;
using PolicyService.Domain.Policies;
using PolicyService.Domain.Renewals;

namespace PolicyService.Application.Features.Renewals;

// Business document 6.6 (baseline): offer → approve (issues the renewal policy, linked to the previous one) or decline.

public sealed record CreateRenewalCommand(Guid PolicyId, decimal? PremiumAmount = null, DateOnly? EffectiveDate = null, DateOnly? ExpirationDate = null)
    : ICommand<RenewalDto>;

internal sealed class CreateRenewalValidator : AbstractValidator<CreateRenewalCommand>
{
    public CreateRenewalValidator()
    {
        RuleFor(c => c.PolicyId).NotEmpty();
        RuleFor(c => c.PremiumAmount).GreaterThan(0);
        RuleFor(c => c.ExpirationDate).GreaterThan(c => c.EffectiveDate).When(c => c.EffectiveDate is not null && c.ExpirationDate is not null);
    }
}

internal sealed class CreateRenewalHandler(
    IReadRepository<Policy, PolicyId> policies,
    IRepository<PolicyRenewal, RenewalId> renewals,
    ICurrentUser user,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<CreateRenewalCommand, RenewalDto>
{
    public async Task<RenewalDto> Handle(CreateRenewalCommand request, CancellationToken cancellationToken)
    {
        var policy = await policies.LoadAsync(request.PolicyId, cancellationToken);
        var renewal = PolicyRenewal.Offer(policy, request.PremiumAmount, request.EffectiveDate, request.ExpirationDate, user.UserId, clock.UtcNow);
        renewals.Add(renewal);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return renewal.ToDto();
    }
}

/// <summary>Issues the renewal policy (a new policy whose previousPolicyId is the renewed one).</summary>
public sealed record ApproveRenewalCommand(Guid RenewalId) : ICommand<RenewalDto>;

internal sealed class ApproveRenewalHandler(
    IReadRepository<Policy, PolicyId> policies,
    IRepository<PolicyRenewal, RenewalId> renewals,
    PolicyIssuer issuer,
    ICurrentUser user,
    IDateTimeProvider clock,
    IUnitOfWork unitOfWork)
    : ICommandHandler<ApproveRenewalCommand, RenewalDto>
{
    public async Task<RenewalDto> Handle(ApproveRenewalCommand request, CancellationToken cancellationToken)
    {
        var renewal = await renewals.LoadAsync(request.RenewalId, cancellationToken);
        var previous = await policies.LoadAsync(renewal.PolicyId, cancellationToken);

        var renewed = await issuer.IssueAsync(
            renewal.IssuanceFor(previous, issuer.PaymentRequiredFor(previous.ProductId), user.UserId), cancellationToken);
        renewal.Complete(renewed, user.UserId, clock.UtcNow);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return renewal.ToDto();
    }
}

public sealed record DeclineRenewalCommand(Guid RenewalId, string Reason) : ICommand<RenewalDto>;

internal sealed class DeclineRenewalValidator : AbstractValidator<DeclineRenewalCommand>
{
    public DeclineRenewalValidator()
    {
        RuleFor(c => c.RenewalId).NotEmpty();
        RuleFor(c => c.Reason).NotEmpty().MaximumLength(1000);
    }
}

internal sealed class DeclineRenewalHandler(
    IRepository<PolicyRenewal, RenewalId> renewals, ICurrentUser user, IDateTimeProvider clock, IUnitOfWork unitOfWork)
    : ICommandHandler<DeclineRenewalCommand, RenewalDto>
{
    public async Task<RenewalDto> Handle(DeclineRenewalCommand request, CancellationToken cancellationToken)
    {
        var renewal = await renewals.LoadAsync(request.RenewalId, cancellationToken);
        renewal.Decline(request.Reason, user.UserId, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return renewal.ToDto();
    }
}

/// <summary>A policy's renewal offers, newest first.</summary>
public sealed record GetPolicyRenewalsQuery(Guid PolicyId) : IQuery<IReadOnlyList<RenewalDto>>;

internal sealed class GetPolicyRenewalsHandler(IReadRepository<PolicyRenewal, RenewalId> renewals, ICurrentUser user)
    : IQueryHandler<GetPolicyRenewalsQuery, IReadOnlyList<RenewalDto>>
{
    public async Task<IReadOnlyList<RenewalDto>> Handle(GetPolicyRenewalsQuery request, CancellationToken cancellationToken) =>
        (await renewals.ListAsync(new RenewalsOfPolicySpec(request.PolicyId, user.CustomerId), cancellationToken))
            .Select(r => r.ToDto()).ToList();
}
