namespace PolicyService.IntegrationTests.Api;

internal static class Requests
{
    public const string PolicyFields = """
        id policyNumber status customerId productId applicationId effectiveDate expirationDate premiumAmount currency
        paymentRequired paymentReference previousPolicyId channel cancellationEffectiveDate
        policyholder { customerId fullName }
        insuredParties { fullName relationship }
        beneficiaries { fullName allocationPercentage }
        coverages { coverageCode sumInsured currency }
        history { action previousStatus newStatus performedBy changes { key value } }
        """;

    public static readonly string IssuePolicy = $$"""
        mutation Issue($input: IssuePolicyInput!) { issuePolicy(input: $input) { {{PolicyFields}} } }
        """;

    public static readonly string ActivatePolicy = $$"""
        mutation Activate($input: ActivatePolicyInput!) { activatePolicy(input: $input) { {{PolicyFields}} } }
        """;

    public static readonly string CancelPolicy = $$"""
        mutation Cancel($input: CancelPolicyInput!) { cancelPolicy(input: $input) { {{PolicyFields}} } }
        """;

    public static readonly string SuspendPolicy = $$"""
        mutation Suspend($input: SuspendPolicyInput!) { suspendPolicy(input: $input) { {{PolicyFields}} } }
        """;

    public static readonly string ReinstatePolicy = $$"""
        mutation Reinstate($input: ReinstatePolicyInput!) { reinstatePolicy(input: $input) { {{PolicyFields}} } }
        """;

    public static readonly string GetPolicy = $$"""
        query Get($id: UUID!) { policy(id: $id) { {{PolicyFields}} } }
        """;

    public static readonly string GetPolicyByNumber = $$"""
        query GetByNumber($n: String!) { policyByNumber(policyNumber: $n) { {{PolicyFields}} } }
        """;

    public const string SearchPolicies = """
        query Search($filter: PolicyFilterInput, $pagination: PaginationInput) {
          policies(filter: $filter, pagination: $pagination) { totalCount page pageSize items { id policyNumber status customerId } }
        }
        """;

    public const string EndorsementFields = """
        id endorsementNumber policyId endorsementType status reason effectiveDate requestedBy decidedBy
        previousValues { premiumAmount beneficiaries { fullName allocationPercentage } }
        newValues { premiumAmount beneficiaries { fullName allocationPercentage } }
        """;

    public static readonly string CreateEndorsement = $$"""
        mutation Create($input: CreateEndorsementInput!) { createEndorsement(input: $input) { {{EndorsementFields}} } }
        """;

    public static readonly string ApproveEndorsement = $$"""
        mutation Approve($input: ApproveEndorsementInput!) { approveEndorsement(input: $input) { {{EndorsementFields}} } }
        """;

    public const string RenewalFields = "id policyId status effectiveDate expirationDate premiumAmount renewedPolicyId renewedPolicyNumber";

    public static readonly string CreateRenewal = $$"""
        mutation Create($input: CreateRenewalInput!) { createRenewal(input: $input) { {{RenewalFields}} } }
        """;

    public static readonly string ApproveRenewal = $$"""
        mutation Approve($input: ApproveRenewalInput!) { approveRenewal(input: $input) { {{RenewalFields}} } }
        """;

    public static object IssueInput(
        Guid? applicationId = null, Guid? decisionId = null, Guid? customerId = null, string? key = null,
        string effectiveDate = "2027-01-01", string expirationDate = "2027-12-31") => new
    {
        input = new
        {
            applicationId = applicationId ?? Guid.NewGuid(),
            underwritingDecisionId = decisionId ?? Guid.NewGuid(),
            customerId = customerId ?? Guid.NewGuid(),
            productId = Guid.NewGuid(),
            effectiveDate,
            expirationDate,
            premiumAmount = 1200.00m,
            currency = "SGD",
            paymentFrequency = "MONTHLY",
            idempotencyKey = key ?? Guid.NewGuid().ToString(),
            applicationNumber = "APP-00000001",
            policyholder = new { fullName = "Jane Doe", email = "jane@example.com" },
            insuredParties = new[] { new { fullName = "Jane Doe", relationship = "SELF", dateOfBirth = "1990-05-01" } },
            beneficiaries = new[]
            {
                new { fullName = "John Doe", relationship = "SPOUSE", allocationPercentage = 70m },
                new { fullName = "Kid Doe", relationship = "CHILD", allocationPercentage = 30m },
            },
            coverages = new[]
            {
                new { coverageCode = "HOSPITAL", coverageName = "Hospitalization", sumInsured = 100000m, premiumAmount = 900m },
                new { coverageCode = "OUTPATIENT", coverageName = "Outpatient", sumInsured = 10000m, premiumAmount = 300m },
            },
        },
    };
}
