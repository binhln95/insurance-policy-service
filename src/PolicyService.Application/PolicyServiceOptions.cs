namespace PolicyService.Application;

/// <summary>The <c>Policy</c> configuration section: business rules that differ per deployment or product.</summary>
public sealed class PolicyServiceOptions
{
    public const string SectionName = "Policy";

    /// <summary>IANA time zone of the business calendar (effective/expiration dates, scheduled jobs).</summary>
    public string BusinessTimeZone { get; set; } = "Asia/Singapore";

    public IssuanceOptions Issuance { get; set; } = new();

    public LifecycleOptions Lifecycle { get; set; } = new();
}

/// <summary>
/// Business document 2: whether payment comes before activation is a product rule, not one universal workflow.
/// </summary>
public sealed class IssuanceOptions
{
    /// <summary>Default for every product: issued policies wait in PendingPayment until payment is confirmed.</summary>
    public bool PaymentRequired { get; set; } = true;

    /// <summary>Products that may be activated before payment (they start in PendingActivation).</summary>
    public List<Guid> PaymentNotRequiredProductIds { get; set; } = [];

    public bool PaymentRequiredFor(Guid productId) => PaymentRequired && !PaymentNotRequiredProductIds.Contains(productId);
}

/// <summary>The scheduled lifecycle job: activation on the effective date, expiration, lapse (business document 12).</summary>
public sealed class LifecycleOptions
{
    public bool Enabled { get; set; } = true;

    public int IntervalMinutes { get; set; } = 60;

    /// <summary>Policies per transition per run; the rest wait for the next run.</summary>
    public int BatchSize { get; set; } = 200;

    /// <summary>A policy suspended this long lapses.</summary>
    public int LapseAfterSuspendedDays { get; set; } = 90;
}
