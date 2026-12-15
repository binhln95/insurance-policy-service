using FluentValidation;
using Microsoft.Extensions.Options;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Application.Common.Messaging;
using PolicyService.Application.Features.Policies.Common;
using PolicyService.Domain.Common;
using PolicyService.Domain.Policies;

namespace PolicyService.Application.Features.Policies;

// ---- Activate (business document 6.3) ---------------------------------------------------------------------------

/// <summary>
/// Activates a policy. With a <see cref="PaymentReference"/>, first records the required payment of a PendingPayment
/// policy (an administrator confirming it); the policy then stays PendingActivation if its effective date is ahead.
/// </summary>
public sealed record ActivatePolicyCommand(Guid PolicyId, string? PaymentReference = null) : ICommand<PolicyDto>;

internal sealed class ActivatePolicyValidator : AbstractValidator<ActivatePolicyCommand>
{
    public ActivatePolicyValidator()
    {
        RuleFor(c => c.PolicyId).NotEmpty();
        RuleFor(c => c.PaymentReference).MaximumLength(100);
    }
}

internal sealed class ActivatePolicyHandler(
    IRepository<Policy, PolicyId> policies, IBusinessCalendar calendar, ICurrentUser user, IDateTimeProvider clock, IUnitOfWork unitOfWork)
    : ICommandHandler<ActivatePolicyCommand, PolicyDto>
{
    public async Task<PolicyDto> Handle(ActivatePolicyCommand request, CancellationToken cancellationToken)
    {
        var policy = await policies.LoadAsync(request.PolicyId, cancellationToken);
        if (!string.IsNullOrWhiteSpace(request.PaymentReference) && policy.Status == PolicyStatus.PendingPayment)
        {
            policy.ConfirmPayment(request.PaymentReference, calendar.Today, user.UserId, clock.UtcNow);
        }
        else
        {
            policy.Activate(calendar.Today, user.UserId, clock.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return policy.ToDto();
    }
}

// ---- Cancel (business document 6.4) -----------------------------------------------------------------------------

public sealed record CancelPolicyCommand(Guid PolicyId, string CancellationReason, DateOnly EffectiveDate) : ICommand<PolicyDto>;

internal sealed class CancelPolicyValidator : AbstractValidator<CancelPolicyCommand>
{
    public CancelPolicyValidator()
    {
        RuleFor(c => c.PolicyId).NotEmpty();
        RuleFor(c => c.CancellationReason).NotEmpty().MaximumLength(1000);
    }
}

internal sealed class CancelPolicyHandler(IRepository<Policy, PolicyId> policies, ICurrentUser user, IDateTimeProvider clock, IUnitOfWork unitOfWork)
    : ICommandHandler<CancelPolicyCommand, PolicyDto>
{
    public async Task<PolicyDto> Handle(CancelPolicyCommand request, CancellationToken cancellationToken)
    {
        var policy = await policies.LoadAsync(request.PolicyId, cancellationToken);
        policy.Cancel(request.CancellationReason, request.EffectiveDate, user.UserId, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return policy.ToDto();
    }
}

// ---- Suspend / reinstate ------------------------------------------------------------------------------------------

public sealed record SuspendPolicyCommand(Guid PolicyId, string Reason) : ICommand<PolicyDto>;

public sealed record ReinstatePolicyCommand(Guid PolicyId, string Reason) : ICommand<PolicyDto>;

internal sealed class SuspendPolicyValidator : AbstractValidator<SuspendPolicyCommand>
{
    public SuspendPolicyValidator()
    {
        RuleFor(c => c.PolicyId).NotEmpty();
        RuleFor(c => c.Reason).NotEmpty().MaximumLength(1000);
    }
}

internal sealed class ReinstatePolicyValidator : AbstractValidator<ReinstatePolicyCommand>
{
    public ReinstatePolicyValidator()
    {
        RuleFor(c => c.PolicyId).NotEmpty();
        RuleFor(c => c.Reason).NotEmpty().MaximumLength(1000);
    }
}

internal sealed class SuspendPolicyHandler(IRepository<Policy, PolicyId> policies, ICurrentUser user, IDateTimeProvider clock, IUnitOfWork unitOfWork)
    : ICommandHandler<SuspendPolicyCommand, PolicyDto>
{
    public async Task<PolicyDto> Handle(SuspendPolicyCommand request, CancellationToken cancellationToken)
    {
        var policy = await policies.LoadAsync(request.PolicyId, cancellationToken);
        policy.Suspend(request.Reason, user.UserId, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return policy.ToDto();
    }
}

internal sealed class ReinstatePolicyHandler(
    IRepository<Policy, PolicyId> policies, IBusinessCalendar calendar, ICurrentUser user, IDateTimeProvider clock, IUnitOfWork unitOfWork)
    : ICommandHandler<ReinstatePolicyCommand, PolicyDto>
{
    public async Task<PolicyDto> Handle(ReinstatePolicyCommand request, CancellationToken cancellationToken)
    {
        var policy = await policies.LoadAsync(request.PolicyId, cancellationToken);
        policy.Reinstate(request.Reason, calendar.Today, user.UserId, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return policy.ToDto();
    }
}

// ---- Documents (business document 8.7) ----------------------------------------------------------------------------

/// <summary>Records the metadata of a document already stored in S3 (by the document capability).</summary>
public sealed record AddPolicyDocumentCommand(Guid PolicyId, string DocumentType, string StorageKey, string FileName, DateTime? GeneratedAt = null)
    : ICommand<PolicyDocumentDto>;

internal sealed class AddPolicyDocumentValidator : AbstractValidator<AddPolicyDocumentCommand>
{
    public AddPolicyDocumentValidator()
    {
        RuleFor(c => c.PolicyId).NotEmpty();
        RuleFor(c => c.DocumentType).NotEmpty().MaximumLength(50);
        RuleFor(c => c.StorageKey).NotEmpty().MaximumLength(500);
        RuleFor(c => c.FileName).NotEmpty().MaximumLength(255);
    }
}

internal sealed class AddPolicyDocumentHandler(
    IRepository<Policy, PolicyId> policies, ICurrentUser user, IDateTimeProvider clock, IUnitOfWork unitOfWork)
    : ICommandHandler<AddPolicyDocumentCommand, PolicyDocumentDto>
{
    public async Task<PolicyDocumentDto> Handle(AddPolicyDocumentCommand request, CancellationToken cancellationToken)
    {
        var policy = await policies.LoadAsync(request.PolicyId, cancellationToken);
        var now = clock.UtcNow;
        var generatedAt = request.GeneratedAt?.ToUniversalTime() ?? now;
        var document = policy.AddDocument(request.DocumentType, request.StorageKey, request.FileName, generatedAt, user.UserId, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return document.ToDto(policy.Id.Value);
    }
}

// ---- Payment integration (business document 10.3) ------------------------------------------------------------------

/// <summary>Payment's confirmation of a policy's required payment.</summary>
/// <returns>False when this payment was already recorded.</returns>
public sealed record HandlePaymentConfirmedCommand(Guid PolicyId, string PaymentReference, decimal? Amount, string? Currency) : ICommand<bool>;

internal sealed class HandlePaymentConfirmedHandler(
    IRepository<Policy, PolicyId> policies, IBusinessCalendar calendar, IDateTimeProvider clock)
    : ICommandHandler<HandlePaymentConfirmedCommand, bool>
{
    public const string Actor = "event:payment";

    public async Task<bool> Handle(HandlePaymentConfirmedCommand request, CancellationToken cancellationToken)
    {
        var policy = await policies.LoadAsync(request.PolicyId, cancellationToken);

        // Validate the payment's relationship to the policy (same contract currency, a real amount).
        if (request.Currency is { } currency && !string.Equals(currency.Trim(), policy.Currency, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("payment.currency_mismatch", $"The payment is in {currency}, the policy in {policy.Currency}.");
        }

        if (request.Amount is <= 0)
        {
            throw new DomainException("payment.amount_invalid", "The payment amount must be greater than zero.");
        }

        // The event processor saves, together with its inbox record.
        return policy.ConfirmPayment(request.PaymentReference, calendar.Today, Actor, clock.UtcNow);
    }
}

// ---- Scheduled transitions (business document 6.7, 12) --------------------------------------------------------------

/// <summary>
/// Applies whichever time-based transition is due for one policy: activation on its effective date, expiration after
/// its expiration date, or lapse after a long suspension. Safe to retry: does nothing when nothing is due.
/// </summary>
/// <returns>The history action applied (ACTIVATED, EXPIRED, LAPSED), or null.</returns>
public sealed record ApplyScheduledTransitionCommand(Guid PolicyId) : ICommand<string?>;

internal sealed class ApplyScheduledTransitionHandler(
    IRepository<Policy, PolicyId> policies,
    IBusinessCalendar calendar,
    IDateTimeProvider clock,
    IOptions<PolicyServiceOptions> options,
    IUnitOfWork unitOfWork)
    : ICommandHandler<ApplyScheduledTransitionCommand, string?>
{
    public async Task<string?> Handle(ApplyScheduledTransitionCommand request, CancellationToken cancellationToken)
    {
        if (await policies.GetByIdAsync(new PolicyId(request.PolicyId), cancellationToken) is not { } policy)
        {
            return null;
        }

        var today = calendar.Today;
        var now = clock.UtcNow;
        var applied =
            policy.ActivateIfDue(today, now) ? "ACTIVATED"
            : policy.ExpireIfDue(today, now) ? "EXPIRED"
            : policy.LapseIfDue(today, options.Value.Lifecycle.LapseAfterSuspendedDays, now) ? "LAPSED"
            : null;

        if (applied is not null)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return applied;
    }
}
