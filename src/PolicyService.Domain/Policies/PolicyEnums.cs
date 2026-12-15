namespace PolicyService.Domain.Policies;

/// <summary>Business document 5.1. Not every product uses every status.</summary>
/// <remarks>
/// <code>
/// PendingIssuance ──┬──► PendingPayment ──(payment confirmed)──┬──► Active ──┬──► Suspended ──► Active (reinstated)
///                   │                                          │             │       └──────► Lapsed
///                   └──► PendingActivation ──(effective date)──┘             ├──► Cancelled
///                                                                            ├──► Lapsed
///                                                                            └──► Expired
/// </code>
/// PendingPayment, PendingActivation and Suspended policies can also be cancelled. Cancelled, Expired, Lapsed and Rejected
/// are final: an expired policy is continued by a renewal (a new policy), never by reactivation.
/// </remarks>
public enum PolicyStatus
{
    PendingIssuance,
    PendingPayment,
    PendingActivation,
    Active,
    Suspended,
    Lapsed,
    Cancelled,
    Expired,
    Rejected,
}

/// <summary>How the policy was issued.</summary>
public enum IssuanceChannel
{
    /// <summary>issuePolicy mutation, with the underwriting decision verified against Underwriting.</summary>
    Api,

    /// <summary>Quotation's ApplicationApproved event (sent only after Underwriting approved the application).</summary>
    Event,

    /// <summary>An approved renewal of an earlier policy.</summary>
    Renewal,
}

/// <summary>Same members as Quotation's PaymentFrequency.</summary>
public enum PaymentFrequency
{
    Annual,
    SemiAnnual,
    Quarterly,
    Monthly,
}

public enum PartyType
{
    Individual,
    Organization,
}
