using PolicyService.Domain.Common;

namespace PolicyService.Domain.Policies;

public readonly record struct PolicyId(Guid Value)
{
    public static PolicyId New() => new(Uuid7.NewGuid());

    public override string ToString() => Value.ToString();
}

/// <summary>An amount in one currency (ISO 4217 code, upper case), rounded to 2 decimals.</summary>
public sealed record Money
{
    public Money(decimal amount, string? currency)
    {
        if (amount < 0)
        {
            throw new DomainException("money.negative", "An amount cannot be negative.");
        }

        Amount = decimal.Round(amount, 2, MidpointRounding.ToEven);
        Currency = CurrencyCode(currency);
    }

    public decimal Amount { get; }

    public string Currency { get; }

    public static string CurrencyCode(string? currency)
    {
        var code = currency?.Trim().ToUpperInvariant();
        if (code is not { Length: 3 } || !code.All(char.IsAsciiLetterUpper))
        {
            throw new DomainException("money.currency_invalid", "Currency must be a 3-letter ISO 4217 code.");
        }

        return code;
    }
}

/// <summary>The contractual coverage period: from the start of <see cref="EffectiveDate"/> to the end of <see cref="ExpirationDate"/>.</summary>
public sealed record PolicyPeriod
{
    public PolicyPeriod(DateOnly effectiveDate, DateOnly expirationDate)
    {
        if (effectiveDate >= expirationDate)
        {
            throw new DomainException("policy.period_invalid", "The effective date must be before the expiration date.");
        }

        EffectiveDate = effectiveDate;
        ExpirationDate = expirationDate;
    }

    public DateOnly EffectiveDate { get; }

    public DateOnly ExpirationDate { get; }

    public bool Contains(DateOnly date) => date >= EffectiveDate && date <= ExpirationDate;
}

/// <summary>
/// The policyholder as recorded at issuance (or by an endorsement): who owns the contract. Contractual data, kept even
/// if Customer Service later changes the profile. Event-issued policies only have the customer reference.
/// </summary>
public sealed record PolicyholderSnapshot(
    Guid CustomerId,
    PartyType PartyType = PartyType.Individual,
    string? FullName = null,
    DateOnly? DateOfBirth = null,
    string? IdentificationNumber = null,
    string? Email = null,
    string? PhoneNumber = null,
    string? Address = null)
{
    internal PolicyholderSnapshot Validated()
    {
        Guard.NotEmpty(CustomerId, "policyholder.customer_required", "Policyholder customer id");
        return this with
        {
            FullName = Guard.Optional(FullName, "policyholder.invalid", "Policyholder name", 255),
            IdentificationNumber = Guard.Optional(IdentificationNumber, "policyholder.invalid", "Policyholder identification", 100),
            Email = Guard.Optional(Email, "policyholder.invalid", "Policyholder email", 255),
            PhoneNumber = Guard.Optional(PhoneNumber, "policyholder.invalid", "Policyholder phone", 50),
            Address = Guard.Optional(Address, "policyholder.invalid", "Policyholder address", 1000),
        };
    }
}

/// <summary>Details of a person covered by the policy, as given at issuance or by an endorsement.</summary>
public sealed record InsuredPartyDetails(
    string FullName,
    string Relationship,
    Guid? CustomerId = null,
    DateOnly? DateOfBirth = null,
    string? Gender = null,
    string? IdentificationNumber = null);

/// <summary>A beneficiary and the share of the benefits they receive (percent, 0 &lt; x ≤ 100).</summary>
public sealed record BeneficiaryDetails(
    string FullName,
    string Relationship,
    decimal AllocationPercentage,
    string? IdentificationNumber = null);

/// <summary>A coverage of the contract. Name, limit and premium are optional for event-issued policies (codes only).</summary>
public sealed record CoverageDetails(
    string CoverageCode,
    string? CoverageName = null,
    decimal? SumInsured = null,
    decimal? PremiumAmount = null);
