using FluentValidation;
using PolicyService.Domain.Endorsements;
using PolicyService.Domain.Policies;

namespace PolicyService.Application.Features.Policies.Common;

// Inputs shared by commands and the GraphQL API. Domain invariants (allocations add up to 100, one coverage per code...)
// are enforced by the aggregate; validators only catch malformed input early, with field-level messages.

/// <summary>Policyholder details. The customer is always the policy's customer, so it is not part of the input.</summary>
public sealed record PolicyholderInput(
    PartyType PartyType = PartyType.Individual,
    string? FullName = null,
    DateOnly? DateOfBirth = null,
    string? IdentificationNumber = null,
    string? Email = null,
    string? PhoneNumber = null,
    string? Address = null)
{
    public PolicyholderSnapshot ToDomain(Guid customerId) =>
        new(customerId, PartyType, FullName, DateOfBirth, IdentificationNumber, Email, PhoneNumber, Address);
}

public sealed record InsuredPartyInput(
    string FullName,
    string Relationship,
    Guid? CustomerId = null,
    DateOnly? DateOfBirth = null,
    string? Gender = null,
    string? IdentificationNumber = null)
{
    public InsuredPartyDetails ToDomain() => new(FullName, Relationship, CustomerId, DateOfBirth, Gender, IdentificationNumber);
}

public sealed record BeneficiaryInput(string FullName, string Relationship, decimal AllocationPercentage, string? IdentificationNumber = null)
{
    public BeneficiaryDetails ToDomain() => new(FullName, Relationship, AllocationPercentage, IdentificationNumber);
}

public sealed record CoverageInput(string CoverageCode, string? CoverageName = null, decimal? SumInsured = null, decimal? PremiumAmount = null)
{
    public CoverageDetails ToDomain() => new(CoverageCode, CoverageName, SumInsured, PremiumAmount);
}

/// <summary>The parts an endorsement replaces; leave a part out to keep it. A list replaces the whole list.</summary>
public sealed record EndorsementChangesInput(
    PolicyholderInput? Policyholder = null,
    IReadOnlyList<InsuredPartyInput>? InsuredParties = null,
    IReadOnlyList<BeneficiaryInput>? Beneficiaries = null,
    IReadOnlyList<CoverageInput>? Coverages = null,
    decimal? PremiumAmount = null)
{
    public EndorsementChanges ToDomain(Guid customerId) => new(
        Policyholder?.ToDomain(customerId),
        InsuredParties?.Select(p => p.ToDomain()).ToList(),
        Beneficiaries?.Select(b => b.ToDomain()).ToList(),
        Coverages?.Select(c => c.ToDomain()).ToList(),
        PremiumAmount);
}

public sealed record PolicyFilter(
    Guid? CustomerId = null,
    Guid? ProductId = null,
    PolicyStatus? Status = null,
    Guid? ApplicationId = null,
    DateOnly? EffectiveFrom = null,
    DateOnly? EffectiveTo = null,
    DateOnly? ExpirationFrom = null,
    DateOnly? ExpirationTo = null,
    int Page = 1,
    int PageSize = 20);

internal static class InputRules
{
    public static void Party<T>(this AbstractValidator<T> v, Func<T, string> name, Func<T, string> relationship, Func<T, string?> identification)
    {
        v.RuleFor(x => name(x)).NotEmpty().MaximumLength(255).OverridePropertyName("FullName");
        v.RuleFor(x => relationship(x)).NotEmpty().MaximumLength(50).OverridePropertyName("Relationship");
        v.RuleFor(x => identification(x)).MaximumLength(100).OverridePropertyName("IdentificationNumber");
    }
}

internal sealed class InsuredPartyInputValidator : AbstractValidator<InsuredPartyInput>
{
    public InsuredPartyInputValidator() => this.Party(p => p.FullName, p => p.Relationship, p => p.IdentificationNumber);
}

internal sealed class BeneficiaryInputValidator : AbstractValidator<BeneficiaryInput>
{
    public BeneficiaryInputValidator()
    {
        this.Party(b => b.FullName, b => b.Relationship, b => b.IdentificationNumber);
        RuleFor(b => b.AllocationPercentage).GreaterThan(0).LessThanOrEqualTo(100);
    }
}

internal sealed class CoverageInputValidator : AbstractValidator<CoverageInput>
{
    public CoverageInputValidator()
    {
        RuleFor(c => c.CoverageCode).NotEmpty().MaximumLength(50);
        RuleFor(c => c.CoverageName).MaximumLength(255);
        RuleFor(c => c.SumInsured).GreaterThanOrEqualTo(0);
        RuleFor(c => c.PremiumAmount).GreaterThanOrEqualTo(0);
    }
}

internal sealed class PolicyholderInputValidator : AbstractValidator<PolicyholderInput>
{
    public PolicyholderInputValidator()
    {
        RuleFor(p => p.FullName).MaximumLength(255);
        RuleFor(p => p.IdentificationNumber).MaximumLength(100);
        RuleFor(p => p.Email).MaximumLength(255).EmailAddress().When(p => !string.IsNullOrWhiteSpace(p.Email));
        RuleFor(p => p.PhoneNumber).MaximumLength(50);
        RuleFor(p => p.Address).MaximumLength(1000);
    }
}
