using System.Globalization;
using PolicyService.Domain.Common;
using PolicyService.Domain.Endorsements;

namespace PolicyService.Domain.Policies;

/// <summary>Everything needed to issue a policy, already validated against its source (application or earlier policy).</summary>
public sealed record PolicyIssuance(
    Guid TenantId,
    Guid CustomerId,
    Guid ProductId,
    Guid? ProductVersionId,
    Guid? PlanId,
    Guid? ApplicationId,
    string? ApplicationNumber,
    Guid? QuotationId,
    string? UnderwritingReference,
    PolicyPeriod Period,
    Money Premium,
    PaymentFrequency PaymentFrequency,
    bool PaymentRequired,
    PolicyholderSnapshot Policyholder,
    IReadOnlyList<InsuredPartyDetails> InsuredParties,
    IReadOnlyList<BeneficiaryDetails> Beneficiaries,
    IReadOnlyList<CoverageDetails> Coverages,
    IssuanceChannel Channel,
    string? IdempotencyKey,
    Guid? PreviousPolicyId,
    string? IssuedBy);

/// <summary>
/// The insurance contract (business document 4.1, 7.1): the aggregate root of this service. It keeps the contractual
/// snapshots taken at issuance (policyholder, insured parties, beneficiaries, coverages, premium, period), enforces the
/// lifecycle of <see cref="PolicyStatus"/> and records every status change and material change in its history.
/// </summary>
/// <remarks>
/// Status changes take effect immediately; dates passed with them (cancellation effective date) are recorded as
/// contractual facts. Material changes go through <see cref="PolicyEndorsement"/>: there is no generic update.
/// </remarks>
public sealed class Policy : AggregateRoot<PolicyId>
{
    public const string SystemActor = "system";

    /// <summary>Statuses from which nothing but history reads are possible.</summary>
    public static readonly IReadOnlyList<PolicyStatus> FinalStatuses =
        [PolicyStatus.Cancelled, PolicyStatus.Expired, PolicyStatus.Lapsed, PolicyStatus.Rejected];

    private readonly List<InsuredParty> _insuredParties = [];
    private readonly List<Beneficiary> _beneficiaries = [];
    private readonly List<PolicyCoverage> _coverages = [];
    private readonly List<PolicyHistoryEntry> _history = [];
    private readonly List<PolicyDocument> _documents = [];

    private Policy()
    {
    }

    private Policy(PolicyId id) : base(id)
    {
    }

    public Guid TenantId { get; private set; }

    /// <summary>Unique, e.g. POL-2026-000001.</summary>
    public string PolicyNumber { get; private set; } = null!;

    public Guid CustomerId { get; private set; }

    public Guid ProductId { get; private set; }

    public Guid? ProductVersionId { get; private set; }

    public Guid? PlanId { get; private set; }

    /// <summary>Quotation's application this policy was issued from (one policy per application). Null for renewals.</summary>
    public Guid? ApplicationId { get; private set; }

    public string? ApplicationNumber { get; private set; }

    public Guid? QuotationId { get; private set; }

    /// <summary>The underwriting case or decision that approved the application.</summary>
    public string? UnderwritingReference { get; private set; }

    public PolicyStatus Status { get; private set; }

    public DateOnly EffectiveDate { get; private set; }

    public DateOnly ExpirationDate { get; private set; }

    public DateTime IssuedAt { get; private set; }

    public string? IssuedBy { get; private set; }

    public decimal PremiumAmount { get; private set; }

    public string Currency { get; private set; } = null!;

    public PaymentFrequency PaymentFrequency { get; private set; }

    /// <summary>Product rule at issuance: the policy waits in PendingPayment until payment is confirmed.</summary>
    public bool PaymentRequired { get; private set; }

    public string? PaymentReference { get; private set; }

    public DateTime? PaymentConfirmedAt { get; private set; }

    public DateTime? ActivatedAt { get; private set; }

    public DateTime? SuspendedAt { get; private set; }

    public DateTime? CancelledAt { get; private set; }

    public DateOnly? CancellationEffectiveDate { get; private set; }

    public string? CancellationReason { get; private set; }

    public DateTime? TerminatedAt { get; private set; }

    /// <summary>The policy this one renews.</summary>
    public Guid? PreviousPolicyId { get; private set; }

    public IssuanceChannel Channel { get; private set; }

    /// <summary>The issuePolicy caller's key: resending the same request returns this policy.</summary>
    public string? IdempotencyKey { get; private set; }

    public PolicyholderSnapshot Policyholder { get; private set; } = null!;

    public IReadOnlyList<InsuredParty> InsuredParties => _insuredParties;

    public IReadOnlyList<Beneficiary> Beneficiaries => _beneficiaries;

    public IReadOnlyList<PolicyCoverage> Coverages => _coverages;

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<PolicyHistoryEntry> History => _history;

    public IReadOnlyList<PolicyDocument> Documents => _documents;

    public PolicyPeriod Period => new(EffectiveDate, ExpirationDate);

    public bool IsFinal => FinalStatuses.Contains(Status);

    // ---- Issuance -----------------------------------------------------------------------------------------------

    /// <summary>
    /// Issues a policy (business document 3.1 steps 5-7): snapshots the contract, then moves PendingIssuance to
    /// PendingPayment when the product requires payment first, else to PendingActivation.
    /// </summary>
    public static Policy Issue(PolicyIssuance terms, string policyNumber, DateTime utcNow)
    {
        Guard.Utc(utcNow, nameof(utcNow));
        Guard.NotEmpty(terms.TenantId, "policy.tenant_required", "Tenant");
        Guard.NotEmpty(terms.CustomerId, "policy.customer_required", "Customer");
        Guard.NotEmpty(terms.ProductId, "policy.product_required", "Product");
        if (terms.Premium.Amount <= 0)
        {
            throw new DomainException("policy.premium_invalid", "The premium must be greater than zero.");
        }

        if (terms.Policyholder.CustomerId != terms.CustomerId)
        {
            throw new DomainException("policyholder.customer_mismatch", "The policyholder must be the policy's customer.");
        }

        var policy = new Policy(PolicyId.New())
        {
            TenantId = terms.TenantId,
            PolicyNumber = Guard.NotEmpty(policyNumber, "policy.number_required", "Policy number", 50),
            CustomerId = terms.CustomerId,
            ProductId = terms.ProductId,
            ProductVersionId = terms.ProductVersionId,
            PlanId = terms.PlanId,
            ApplicationId = terms.ApplicationId,
            ApplicationNumber = Guard.Optional(terms.ApplicationNumber, "policy.application_invalid", "Application number", 30),
            QuotationId = terms.QuotationId,
            UnderwritingReference = Guard.Optional(terms.UnderwritingReference, "policy.underwriting_invalid", "Underwriting reference", 100),
            Status = PolicyStatus.PendingIssuance,
            EffectiveDate = terms.Period.EffectiveDate,
            ExpirationDate = terms.Period.ExpirationDate,
            IssuedAt = utcNow,
            IssuedBy = terms.IssuedBy,
            PremiumAmount = terms.Premium.Amount,
            Currency = terms.Premium.Currency,
            PaymentFrequency = terms.PaymentFrequency,
            PaymentRequired = terms.PaymentRequired,
            PreviousPolicyId = terms.PreviousPolicyId,
            Channel = terms.Channel,
            IdempotencyKey = Guard.Optional(terms.IdempotencyKey, "policy.idempotency_key_invalid", "Idempotency key", 100),
            Policyholder = terms.Policyholder.Validated(),
        };

        policy.SetInsuredParties(terms.InsuredParties, utcNow);
        policy.SetBeneficiaries(terms.Beneficiaries, utcNow);
        policy.SetCoverages(terms.Coverages, utcNow);

        var initial = terms.PaymentRequired ? PolicyStatus.PendingPayment : PolicyStatus.PendingActivation;
        policy.ChangeStatus(initial, "ISSUED", null, terms.IssuedBy, utcNow, new Dictionary<string, string>
        {
            ["channel"] = terms.Channel.ToString(),
            ["premium"] = $"{policy.PremiumAmount.ToString("0.00", CultureInfo.InvariantCulture)} {policy.Currency}",
            ["period"] = $"{policy.EffectiveDate:yyyy-MM-dd}..{policy.ExpirationDate:yyyy-MM-dd}",
        });

        policy.RaiseDomainEvent(new PolicyIssuedDomainEvent(
            policy.Id.Value, policy.TenantId, policy.PolicyNumber, policy.CustomerId, policy.ProductId, policy.ApplicationId,
            policy.QuotationId, policy.PreviousPolicyId, policy.Status, policy.Channel, policy.EffectiveDate, policy.ExpirationDate,
            policy.PremiumAmount, policy.Currency, policy.PaymentFrequency, policy.PaymentRequired,
            policy.Coverages.Select(c => c.CoverageCode).ToList(), utcNow));

        return policy;
    }

    // ---- Activation and payment ---------------------------------------------------------------------------------

    /// <summary>
    /// Records the required payment (from Payment's event, or an administrator). Activates the policy when its effective
    /// date has come, else leaves it PendingActivation for the scheduled activation. Returns false when this payment was
    /// already recorded (a redelivered event).
    /// </summary>
    public bool ConfirmPayment(string paymentReference, DateOnly today, string? performedBy, DateTime utcNow)
    {
        var reference = Guard.NotEmpty(paymentReference, "policy.payment_reference_required", "Payment reference", 100);
        if (PaymentReference == reference)
        {
            return false;
        }

        if (Status != PolicyStatus.PendingPayment)
        {
            throw new DomainException("policy.payment_not_expected",
                $"A {Describe(Status)} policy is not waiting for payment.");
        }

        PaymentReference = reference;
        PaymentConfirmedAt = utcNow;
        ChangeStatus(PolicyStatus.PendingActivation, "PAYMENT_CONFIRMED", null, performedBy, utcNow,
            new Dictionary<string, string> { ["paymentReference"] = reference });
        RaiseDomainEvent(new PolicyPaymentConfirmedDomainEvent(Id.Value, TenantId, PolicyNumber, CustomerId, ProductId, reference, Status, utcNow));

        if (today >= EffectiveDate)
        {
            Activate(today, performedBy, utcNow);
        }

        return true;
    }

    /// <summary>
    /// PendingActivation → Active (business document 6.3): only once the effective date has come and while the term has
    /// not ended. A policy still waiting for payment, or a cancelled/expired/lapsed one, cannot be activated.
    /// </summary>
    public void Activate(DateOnly today, string? performedBy, DateTime utcNow)
    {
        switch (Status)
        {
            case PolicyStatus.Active:
                throw new DomainException("policy.already_active", "The policy is already active.");
            case PolicyStatus.PendingPayment:
                throw new DomainException("policy.payment_required", "The policy cannot be activated before the required payment is confirmed.");
            case not PolicyStatus.PendingActivation:
                throw new DomainException("policy.not_activatable", $"A {Describe(Status)} policy cannot be activated.");
        }

        if (today < EffectiveDate)
        {
            throw new DomainException("policy.not_yet_effective", $"The policy only takes effect on {EffectiveDate:yyyy-MM-dd}.");
        }

        if (today > ExpirationDate)
        {
            throw new DomainException("policy.term_ended", $"The policy term ended on {ExpirationDate:yyyy-MM-dd}.");
        }

        ActivatedAt = utcNow;
        ChangeStatus(PolicyStatus.Active, "ACTIVATED", null, performedBy, utcNow);
        RaiseDomainEvent(new PolicyActivatedDomainEvent(Id.Value, TenantId, PolicyNumber, CustomerId, ProductId, EffectiveDate, ExpirationDate, utcNow));
    }

    // ---- Cancellation, suspension, reinstatement ----------------------------------------------------------------

    /// <summary>
    /// Contractual cancellation (business document 6.4): needs a reason and an effective date inside the policy period.
    /// Refunds are Payment's business, triggered by PolicyCancelled.
    /// </summary>
    public void Cancel(string reason, DateOnly effectiveDate, string? performedBy, DateTime utcNow)
    {
        var trimmed = Guard.NotEmpty(reason, "policy.cancellation_reason_required", "Cancellation reason", 1000);
        if (Status is not (PolicyStatus.Active or PolicyStatus.Suspended or PolicyStatus.PendingPayment or PolicyStatus.PendingActivation))
        {
            throw new DomainException("policy.not_cancellable", $"A {Describe(Status)} policy cannot be cancelled.");
        }

        if (!Period.Contains(effectiveDate))
        {
            throw new DomainException("policy.cancellation_date_invalid",
                $"The cancellation must take effect within the policy period ({EffectiveDate:yyyy-MM-dd}..{ExpirationDate:yyyy-MM-dd}).");
        }

        var previous = Status;
        CancelledAt = utcNow;
        CancellationEffectiveDate = effectiveDate;
        CancellationReason = trimmed;
        TerminatedAt = utcNow;
        ChangeStatus(PolicyStatus.Cancelled, "CANCELLED", trimmed, performedBy, utcNow,
            new Dictionary<string, string> { ["cancellationEffectiveDate"] = effectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
        RaiseDomainEvent(new PolicyCancelledDomainEvent(
            Id.Value, TenantId, PolicyNumber, CustomerId, ProductId, previous, effectiveDate, EffectiveDate, ExpirationDate,
            PremiumAmount, Currency, trimmed, utcNow));
    }

    /// <summary>Active → Suspended: coverage is temporarily not in force.</summary>
    public void Suspend(string reason, string? performedBy, DateTime utcNow)
    {
        var trimmed = Guard.NotEmpty(reason, "policy.reason_required", "Suspension reason", 1000);
        if (Status != PolicyStatus.Active)
        {
            throw new DomainException("policy.not_suspendable", $"Only an active policy can be suspended; this one is {Describe(Status)}.");
        }

        SuspendedAt = utcNow;
        ChangeStatus(PolicyStatus.Suspended, "SUSPENDED", trimmed, performedBy, utcNow);
        RaiseDomainEvent(new PolicySuspendedDomainEvent(Id.Value, TenantId, PolicyNumber, CustomerId, ProductId, trimmed, utcNow));
    }

    /// <summary>Suspended → Active, only while the term has not ended (an ended term is renewed, not reinstated).</summary>
    public void Reinstate(string reason, DateOnly today, string? performedBy, DateTime utcNow)
    {
        var trimmed = Guard.NotEmpty(reason, "policy.reason_required", "Reinstatement reason", 1000);
        if (Status != PolicyStatus.Suspended)
        {
            throw new DomainException("policy.not_reinstatable", $"Only a suspended policy can be reinstated; this one is {Describe(Status)}.");
        }

        if (today > ExpirationDate)
        {
            throw new DomainException("policy.term_ended", $"The policy term ended on {ExpirationDate:yyyy-MM-dd}; renew it instead.");
        }

        SuspendedAt = null;
        ChangeStatus(PolicyStatus.Active, "REINSTATED", trimmed, performedBy, utcNow);
        RaiseDomainEvent(new PolicyReinstatedDomainEvent(Id.Value, TenantId, PolicyNumber, CustomerId, ProductId, trimmed, utcNow));
    }

    // ---- Scheduled transitions (retry-safe: each returns false when it does not apply) ---------------------------

    /// <summary>PendingActivation whose effective date has come → Active.</summary>
    public bool ActivateIfDue(DateOnly today, DateTime utcNow)
    {
        if (Status != PolicyStatus.PendingActivation || today < EffectiveDate || today > ExpirationDate)
        {
            return false;
        }

        Activate(today, SystemActor, utcNow);
        return true;
    }

    /// <summary>Active after the end of its expiration date → Expired (business document 6.7).</summary>
    public bool ExpireIfDue(DateOnly today, DateTime utcNow)
    {
        if (Status != PolicyStatus.Active || today <= ExpirationDate)
        {
            return false;
        }

        TerminatedAt = utcNow;
        ChangeStatus(PolicyStatus.Expired, "EXPIRED", "Policy term ended", SystemActor, utcNow);
        RaiseDomainEvent(new PolicyExpiredDomainEvent(Id.Value, TenantId, PolicyNumber, CustomerId, ProductId, ExpirationDate, utcNow));
        return true;
    }

    /// <summary>
    /// Suspended for at least <paramref name="suspendedDays"/> days, or still suspended when the term ends → Lapsed.
    /// </summary>
    public bool LapseIfDue(DateOnly today, int suspendedDays, DateTime utcNow)
    {
        if (Status != PolicyStatus.Suspended || SuspendedAt is not { } since)
        {
            return false;
        }

        var reason = today > ExpirationDate
            ? "Policy term ended while suspended"
            : utcNow - since >= TimeSpan.FromDays(suspendedDays)
                ? $"Suspended for more than {suspendedDays} days"
                : null;
        if (reason is null)
        {
            return false;
        }

        TerminatedAt = utcNow;
        ChangeStatus(PolicyStatus.Lapsed, "LAPSED", reason, SystemActor, utcNow);
        RaiseDomainEvent(new PolicyLapsedDomainEvent(Id.Value, TenantId, PolicyNumber, CustomerId, ProductId, PolicyStatus.Suspended, reason, utcNow));
        return true;
    }

    // ---- Endorsements -------------------------------------------------------------------------------------------

    /// <summary>The policy's current values of the parts <paramref name="changes"/> would change (the endorsement's PreviousValues).</summary>
    public EndorsementChanges CurrentValuesFor(EndorsementChanges changes) => new(
        changes.Policyholder is null ? null : Policyholder,
        changes.InsuredParties is null ? null : InsuredParties.Select(p => p.ToDetails()).ToList(),
        changes.Beneficiaries is null ? null : Beneficiaries.Select(b => b.ToDetails()).ToList(),
        changes.Coverages is null ? null : Coverages.Select(c => c.ToDetails()).ToList(),
        changes.PremiumAmount is null ? null : PremiumAmount);

    /// <summary>Throws if an endorsement could not be applied now (status, or values breaking an invariant).</summary>
    public void EnsureEndorsable(EndorsementChanges changes, DateOnly effectiveDate)
    {
        if (Status is not (PolicyStatus.Active or PolicyStatus.Suspended or PolicyStatus.PendingPayment or PolicyStatus.PendingActivation))
        {
            throw new DomainException("policy.not_endorsable", $"A {Describe(Status)} policy cannot be endorsed.");
        }

        if (!Period.Contains(effectiveDate))
        {
            throw new DomainException("endorsement.effective_date_invalid",
                $"The endorsement must take effect within the policy period ({EffectiveDate:yyyy-MM-dd}..{ExpirationDate:yyyy-MM-dd}).");
        }

        // Build the children on a throwaway list to run their invariants without touching this policy.
        var now = DateTime.UtcNow;
        if (changes.Policyholder is { } holder)
        {
            if (holder.CustomerId != CustomerId)
            {
                throw new DomainException("policyholder.customer_mismatch", "An endorsement cannot change who the customer is.");
            }

            holder.Validated();
        }

        if (changes.InsuredParties is { } parties)
        {
            BuildInsuredParties(parties, now);
        }

        if (changes.Beneficiaries is { } beneficiaries)
        {
            BuildBeneficiaries(beneficiaries, now);
        }

        if (changes.Coverages is { } coverages)
        {
            BuildCoverages(coverages, Currency, now);
        }

        if (changes.PremiumAmount is <= 0)
        {
            throw new DomainException("policy.premium_invalid", "The premium must be greater than zero.");
        }
    }

    /// <summary>Applies an approved endorsement: the only way material contract data changes after issuance.</summary>
    public void ApplyEndorsement(Guid endorsementId, string endorsementNumber, EndorsementChanges changes, DateOnly effectiveDate,
        string? reason, string? performedBy, DateTime utcNow)
    {
        EnsureEndorsable(changes, effectiveDate);

        var changed = new Dictionary<string, string> { ["endorsementNumber"] = endorsementNumber };
        var parts = new List<string>();
        if (changes.Policyholder is { } holder)
        {
            Policyholder = holder.Validated();
            changed["policyholder"] = "updated";
            parts.Add("POLICYHOLDER");
        }

        if (changes.InsuredParties is { } parties)
        {
            changed["insuredParties"] = $"{_insuredParties.Count} → {parties.Count}";
            SetInsuredParties(parties, utcNow);
            parts.Add("INSURED_PARTIES");
        }

        if (changes.Beneficiaries is { } beneficiaries)
        {
            changed["beneficiaries"] = $"{_beneficiaries.Count} → {beneficiaries.Count}";
            SetBeneficiaries(beneficiaries, utcNow);
            parts.Add("BENEFICIARIES");
        }

        if (changes.Coverages is { } coverages)
        {
            changed["coverages"] = $"{string.Join(",", _coverages.Select(c => c.CoverageCode))} → " +
                                   string.Join(",", coverages.Select(c => c.CoverageCode.Trim().ToUpperInvariant()));
            SetCoverages(coverages, utcNow);
            parts.Add("COVERAGES");
        }

        if (changes.PremiumAmount is { } premium)
        {
            var rounded = decimal.Round(premium, 2);
            changed["premiumAmount"] = $"{PremiumAmount.ToString("0.00", CultureInfo.InvariantCulture)} → {rounded.ToString("0.00", CultureInfo.InvariantCulture)}";
            PremiumAmount = rounded;
            parts.Add("PREMIUM");
        }

        changed["effectiveDate"] = effectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        _history.Add(new PolicyHistoryEntry("ENDORSED", Status, Status, changed, reason, performedBy, utcNow));
        RaiseDomainEvent(new PolicyEndorsedDomainEvent(
            Id.Value, TenantId, PolicyNumber, CustomerId, ProductId, endorsementId, parts, PremiumAmount, Currency, effectiveDate, utcNow));
    }

    // ---- Documents ----------------------------------------------------------------------------------------------

    /// <summary>Records a generated document (stored in S3). Versions count up per document type.</summary>
    public PolicyDocument AddDocument(string documentType, string storageKey, string fileName, DateTime generatedAt, string? performedBy, DateTime utcNow)
    {
        var type = Guard.Code(documentType, "document.invalid", "Document type", 50);
        var key = Guard.NotEmpty(storageKey, "document.invalid", "Storage key", 500);
        var name = Guard.NotEmpty(fileName, "document.invalid", "File name", 255);
        var version = _documents.Where(d => d.DocumentType == type).Select(d => d.DocumentVersion).DefaultIfEmpty(0).Max() + 1;

        var document = new PolicyDocument(type, version, key, name, generatedAt, utcNow);
        _documents.Add(document);
        _history.Add(new PolicyHistoryEntry("DOCUMENT_ADDED", Status, Status,
            new Dictionary<string, string> { ["documentType"] = type, ["documentVersion"] = version.ToString(CultureInfo.InvariantCulture) },
            null, performedBy, utcNow));
        return document;
    }

    // ---- Internals ----------------------------------------------------------------------------------------------

    private void ChangeStatus(PolicyStatus target, string action, string? reason, string? performedBy, DateTime utcNow,
        IReadOnlyDictionary<string, string>? changes = null)
    {
        _history.Add(new PolicyHistoryEntry(action, Status, target, changes, reason, performedBy, utcNow));
        Status = target;
    }

    private void SetInsuredParties(IReadOnlyList<InsuredPartyDetails> parties, DateTime utcNow)
    {
        var built = BuildInsuredParties(parties, utcNow);
        _insuredParties.Clear();
        _insuredParties.AddRange(built);
    }

    private void SetBeneficiaries(IReadOnlyList<BeneficiaryDetails> beneficiaries, DateTime utcNow)
    {
        var built = BuildBeneficiaries(beneficiaries, utcNow);
        _beneficiaries.Clear();
        _beneficiaries.AddRange(built);
    }

    private void SetCoverages(IReadOnlyList<CoverageDetails> coverages, DateTime utcNow)
    {
        var built = BuildCoverages(coverages, Currency, utcNow);
        _coverages.Clear();
        _coverages.AddRange(built);
    }

    private static List<InsuredParty> BuildInsuredParties(IReadOnlyList<InsuredPartyDetails> parties, DateTime utcNow) =>
        parties.Select(p => new InsuredParty(p, utcNow)).ToList();

    /// <summary>Beneficiary allocations must add up to exactly 100 percent (when there are beneficiaries).</summary>
    private static List<Beneficiary> BuildBeneficiaries(IReadOnlyList<BeneficiaryDetails> beneficiaries, DateTime utcNow)
    {
        var built = beneficiaries.Select(b => new Beneficiary(b, utcNow)).ToList();
        if (built.Count > 0 && built.Sum(b => b.AllocationPercentage) != 100m)
        {
            throw new DomainException("beneficiary.allocation_total_invalid", "Beneficiary allocations must add up to 100 percent.");
        }

        return built;
    }

    /// <summary>At least one coverage, each code once.</summary>
    private static List<PolicyCoverage> BuildCoverages(IReadOnlyList<CoverageDetails> coverages, string currency, DateTime utcNow)
    {
        var built = coverages.Select(c => new PolicyCoverage(c, currency, utcNow)).ToList();
        if (built.Count == 0)
        {
            throw new DomainException("coverage.required", "A policy needs at least one coverage.");
        }

        if (built.GroupBy(c => c.CoverageCode).Any(g => g.Count() > 1))
        {
            throw new DomainException("coverage.duplicate", "Each coverage code may appear only once.");
        }

        return built;
    }

    internal static string Describe(PolicyStatus status) =>
        string.Concat(status.ToString().Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + c : char.ToUpperInvariant(c).ToString()));
}
