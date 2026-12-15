using PolicyService.Domain.Common;

namespace PolicyService.Domain.Policies;

// Children of the Policy aggregate. They are created and replaced only through Policy, never on their own.

/// <summary>A person covered by the policy (business document 4.3), snapshotted at issuance.</summary>
public sealed class InsuredParty : Entity<Guid>
{
    private InsuredParty()
    {
    }

    internal InsuredParty(InsuredPartyDetails details, DateTime utcNow) : base(Uuid7.NewGuid())
    {
        FullName = Guard.NotEmpty(details.FullName, "insured_party.invalid", "Insured party name", 255);
        Relationship = Guard.Code(details.Relationship, "insured_party.invalid", "Insured party relationship", 50);
        CustomerId = details.CustomerId is { } id && id != Guid.Empty ? id : null;
        DateOfBirth = details.DateOfBirth;
        Gender = Guard.Optional(details.Gender, "insured_party.invalid", "Insured party gender", 20)?.ToUpperInvariant();
        IdentificationNumber = Guard.Optional(details.IdentificationNumber, "insured_party.invalid", "Insured party identification", 100);
        CreatedAt = utcNow;
    }

    public Guid? CustomerId { get; private set; }

    public string FullName { get; private set; } = null!;

    public DateOnly? DateOfBirth { get; private set; }

    public string? Gender { get; private set; }

    public string? IdentificationNumber { get; private set; }

    /// <summary>To the policyholder, e.g. SELF, SPOUSE, CHILD.</summary>
    public string Relationship { get; private set; } = null!;

    public DateTime CreatedAt { get; private set; }

    public InsuredPartyDetails ToDetails() => new(FullName, Relationship, CustomerId, DateOfBirth, Gender, IdentificationNumber);
}

/// <summary>Someone entitled to benefits (business document 4.4).</summary>
public sealed class Beneficiary : Entity<Guid>
{
    private Beneficiary()
    {
    }

    internal Beneficiary(BeneficiaryDetails details, DateTime utcNow) : base(Uuid7.NewGuid())
    {
        FullName = Guard.NotEmpty(details.FullName, "beneficiary.invalid", "Beneficiary name", 255);
        Relationship = Guard.Code(details.Relationship, "beneficiary.invalid", "Beneficiary relationship", 50);
        IdentificationNumber = Guard.Optional(details.IdentificationNumber, "beneficiary.invalid", "Beneficiary identification", 100);
        if (details.AllocationPercentage is <= 0 or > 100)
        {
            throw new DomainException("beneficiary.allocation_invalid", "A beneficiary's allocation must be above 0 and at most 100 percent.");
        }

        AllocationPercentage = decimal.Round(details.AllocationPercentage, 2);
        CreatedAt = utcNow;
    }

    public string FullName { get; private set; } = null!;

    public string Relationship { get; private set; } = null!;

    public string? IdentificationNumber { get; private set; }

    public decimal AllocationPercentage { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public BeneficiaryDetails ToDetails() => new(FullName, Relationship, AllocationPercentage, IdentificationNumber);
}

/// <summary>A contractual coverage (business document 4.5), in the policy's currency.</summary>
public sealed class PolicyCoverage : Entity<Guid>
{
    private PolicyCoverage()
    {
    }

    internal PolicyCoverage(CoverageDetails details, string currency, DateTime utcNow) : base(Uuid7.NewGuid())
    {
        CoverageCode = Guard.Code(details.CoverageCode, "coverage.invalid", "Coverage code", 50);
        CoverageName = Guard.Optional(details.CoverageName, "coverage.invalid", "Coverage name", 255);
        if (details.SumInsured is < 0 || details.PremiumAmount is < 0)
        {
            throw new DomainException("coverage.amount_invalid", "Coverage amounts cannot be negative.");
        }

        SumInsured = details.SumInsured is { } sum ? decimal.Round(sum, 2) : null;
        PremiumAmount = details.PremiumAmount is { } premium ? decimal.Round(premium, 2) : null;
        Currency = currency;
        CreatedAt = utcNow;
    }

    public string CoverageCode { get; private set; } = null!;

    public string? CoverageName { get; private set; }

    public decimal? SumInsured { get; private set; }

    public string Currency { get; private set; } = null!;

    public decimal? PremiumAmount { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public CoverageDetails ToDetails() => new(CoverageCode, CoverageName, SumInsured, PremiumAmount);
}

/// <summary>
/// One line of the policy's audit trail (business document 8.6): a status change or a material change, with the actor.
/// Append-only: entries are never changed or removed.
/// </summary>
public sealed class PolicyHistoryEntry : Entity<Guid>
{
    private PolicyHistoryEntry()
    {
    }

    internal PolicyHistoryEntry(
        string action, PolicyStatus? previousStatus, PolicyStatus newStatus, IReadOnlyDictionary<string, string>? changes,
        string? reason, string? performedBy, DateTime utcNow)
        : base(Uuid7.NewGuid())
    {
        Action = action;
        PreviousStatus = previousStatus;
        NewStatus = newStatus;
        Changes = changes is null ? [] : new Dictionary<string, string>(changes);
        Reason = reason;
        PerformedBy = performedBy;
        CreatedAt = utcNow;
    }

    /// <summary>E.g. ISSUED, ACTIVATED, CANCELLED, ENDORSED.</summary>
    public string Action { get; private set; } = null!;

    public PolicyStatus? PreviousStatus { get; private set; }

    public PolicyStatus NewStatus { get; private set; }

    /// <summary>Changed fields, e.g. <c>premiumAmount: "1200.00 → 1350.00"</c>.</summary>
    public Dictionary<string, string> Changes { get; private set; } = [];

    public string? Reason { get; private set; }

    /// <summary>Identity user id (<c>sub</c>), or <c>system</c> / the event source for automated changes.</summary>
    public string? PerformedBy { get; private set; }

    public DateTime CreatedAt { get; private set; }
}

/// <summary>Metadata of a generated policy document (business document 8.7). The file itself is in S3.</summary>
public sealed class PolicyDocument : Entity<Guid>
{
    private PolicyDocument()
    {
    }

    internal PolicyDocument(string documentType, int documentVersion, string storageKey, string fileName, DateTime generatedAt, DateTime utcNow)
        : base(Uuid7.NewGuid())
    {
        DocumentType = documentType;
        DocumentVersion = documentVersion;
        StorageKey = storageKey;
        FileName = fileName;
        GeneratedAt = generatedAt;
        CreatedAt = utcNow;
    }

    /// <summary>E.g. POLICY_SCHEDULE, CERTIFICATE, ENDORSEMENT_NOTICE.</summary>
    public string DocumentType { get; private set; } = null!;

    /// <summary>1, 2, ... per document type.</summary>
    public int DocumentVersion { get; private set; }

    /// <summary>S3 object key.</summary>
    public string StorageKey { get; private set; } = null!;

    public string FileName { get; private set; } = null!;

    public DateTime GeneratedAt { get; private set; }

    public DateTime CreatedAt { get; private set; }
}
