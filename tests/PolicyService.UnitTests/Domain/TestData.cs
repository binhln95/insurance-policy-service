using PolicyService.Domain.Policies;

namespace PolicyService.UnitTests.Domain;

internal static class TestData
{
    public static readonly Guid Tenant = Guid.Parse("00000000-0000-0000-0000-00000000d001");
    public static readonly DateTime Now = new(2027, 1, 1, 2, 0, 0, DateTimeKind.Utc);
    public static readonly DateOnly Start = new(2027, 1, 1);
    public static readonly DateOnly End = new(2027, 12, 31);

    public static PolicyIssuance Terms(
        bool paymentRequired = true,
        IReadOnlyList<BeneficiaryDetails>? beneficiaries = null,
        IReadOnlyList<CoverageDetails>? coverages = null,
        decimal premium = 1200m,
        DateOnly? start = null,
        DateOnly? end = null)
    {
        var customer = Guid.NewGuid();
        return new PolicyIssuance(
            Tenant, customer, Guid.NewGuid(), null, null, Guid.NewGuid(), "APP-00000001", Guid.NewGuid(), "uw-1",
            new PolicyPeriod(start ?? Start, end ?? End), new Money(premium, "usd"), PaymentFrequency.Annual, paymentRequired,
            new PolicyholderSnapshot(customer, FullName: "Jane Doe"),
            [new InsuredPartyDetails("Jane Doe", "self")],
            beneficiaries ?? [new BeneficiaryDetails("John Doe", "spouse", 60), new BeneficiaryDetails("Kid Doe", "child", 40)],
            coverages ?? [new CoverageDetails("hospital", "Hospitalization", 100_000m, 900m), new CoverageDetails("DENTAL", "Dental", 2_000m, 300m)],
            IssuanceChannel.Api, "key-1", null, "user-1");
    }

    public static Policy Issued(bool paymentRequired = true) => Policy.Issue(Terms(paymentRequired), "POL-2027-000001", Now);

    public static Policy Active()
    {
        var policy = Issued(paymentRequired: false);
        policy.Activate(Start, "admin", Now);
        policy.ClearDomainEvents();
        return policy;
    }
}
