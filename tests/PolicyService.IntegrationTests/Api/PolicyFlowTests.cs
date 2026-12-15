using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace PolicyService.IntegrationTests.Api;

/// <summary>Business document 19 (Definition of Done) through the GraphQL API.</summary>
[Collection(ApiCollection.Name)]
public sealed class PolicyFlowTests(PolicyApiFactory factory)
{
    private static readonly DateTime Jan1 = new(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc);

    private async Task<JsonElement> IssueAsync(GraphQLClient client, object? variables = null)
    {
        var result = await client.SendAsync(Requests.IssuePolicy, variables ?? Requests.IssueInput());
        result.HasErrors.Should().BeFalse(result.ToString());
        return result.Data("issuePolicy");
    }

    [Fact]
    public async Task Issue_snapshots_the_contract_numbers_it_and_publishes_PolicyIssued_through_the_outbox()
    {
        factory.Clock.UtcNow = Jan1;
        var policy = await IssueAsync(factory.GraphQL());

        policy.GetProperty("status").GetString().Should().Be("PENDING_PAYMENT");
        policy.GetProperty("policyNumber").GetString().Should().MatchRegex(@"^POL-2027-\d{6}$");
        policy.GetProperty("channel").GetString().Should().Be("API");
        policy.GetProperty("beneficiaries").GetArrayLength().Should().Be(2);
        policy.GetProperty("coverages")[0].GetProperty("currency").GetString().Should().Be("SGD");
        policy.GetProperty("history")[0].GetProperty("previousStatus").GetString().Should().Be("PENDING_ISSUANCE");

        await using var scope = factory.Scope();
        var id = policy.GetProperty("id").GetGuid();
        var outbox = await factory.Db(scope).OutboxMessages.Where(m => m.Type == "PolicyIssued").ToListAsync();
        var issued = outbox.Select(m => JsonDocument.Parse(m.Payload).RootElement)
            .Single(e => e.GetProperty("data").GetProperty("policyId").GetGuid() == id);
        issued.GetProperty("source").GetString().Should().Be("policy");
        issued.GetProperty("data").GetProperty("status").GetString().Should().Be("PENDING_PAYMENT");
        issued.GetProperty("data").TryGetProperty("fullName", out _).Should().BeFalse("events carry no personal data");
    }

    [Fact]
    public async Task Issuance_is_idempotent_and_one_application_produces_one_policy()
    {
        var client = factory.GraphQL();
        var applicationId = Guid.NewGuid();
        var input = Requests.IssueInput(applicationId: applicationId, key: "idem-" + applicationId);

        var first = await IssueAsync(client, input);
        var again = await IssueAsync(client, input);
        again.GetProperty("id").GetGuid().Should().Be(first.GetProperty("id").GetGuid());

        var otherKey = await client.SendAsync(Requests.IssuePolicy, Requests.IssueInput(applicationId: applicationId));
        otherKey.ErrorCode.Should().Be("CONFLICT");
        otherKey.Extension("reason").Should().Be("policy.already_issued");
    }

    [Fact]
    public async Task A_decision_that_is_not_an_approval_issues_nothing()
    {
        var result = await factory.GraphQL().SendAsync(Requests.IssuePolicy, Requests.IssueInput(decisionId: FakeUnderwriting.Declined));

        result.ErrorCode.Should().Be("CONFLICT");
        result.Extension("reason").Should().Be("policy.underwriting_not_approved");
    }

    [Fact]
    public async Task Invalid_input_is_a_validation_error()
    {
        var result = await factory.GraphQL().SendAsync(Requests.IssuePolicy,
            Requests.IssueInput(effectiveDate: "2027-12-31", expirationDate: "2027-01-01"));

        result.ErrorCode.Should().Be("VALIDATION_ERROR");
    }

    [Fact]
    public async Task Payment_then_activation_then_cancellation()
    {
        factory.Clock.UtcNow = Jan1;
        var client = factory.GraphQL();
        var id = (await IssueAsync(client)).GetProperty("id").GetGuid();

        var notPaid = await client.SendAsync(Requests.ActivatePolicy, new { input = new { policyId = id } });
        notPaid.Extension("reason").Should().Be("policy.payment_required");

        var active = (await client.SendAsync(Requests.ActivatePolicy, new { input = new { policyId = id, paymentReference = "PAY-001" } }))
            .Data("activatePolicy");
        active.GetProperty("status").GetString().Should().Be("ACTIVE");
        active.GetProperty("paymentReference").GetString().Should().Be("PAY-001");

        var noReason = await client.SendAsync(Requests.CancelPolicy,
            new { input = new { policyId = id, cancellationReason = "", effectiveDate = "2027-03-01" } });
        noReason.ErrorCode.Should().Be("VALIDATION_ERROR");

        var cancelled = (await client.SendAsync(Requests.CancelPolicy,
            new { input = new { policyId = id, cancellationReason = "Customer request", effectiveDate = "2027-03-01" } })).Data("cancelPolicy");
        cancelled.GetProperty("status").GetString().Should().Be("CANCELLED");
        cancelled.GetProperty("cancellationEffectiveDate").GetString().Should().Be("2027-03-01");
        cancelled.GetProperty("history").EnumerateArray().Select(h => h.GetProperty("action").GetString())
            .Should().Equal("ISSUED", "PAYMENT_CONFIRMED", "ACTIVATED", "CANCELLED");

        var reactivate = await client.SendAsync(Requests.ActivatePolicy, new { input = new { policyId = id } });
        reactivate.Extension("reason").Should().Be("policy.not_activatable");
    }

    [Fact]
    public async Task Suspend_and_reinstate()
    {
        factory.Clock.UtcNow = Jan1;
        var client = factory.GraphQL();
        var id = (await IssueAsync(client)).GetProperty("id").GetGuid();
        await client.SendAsync(Requests.ActivatePolicy, new { input = new { policyId = id, paymentReference = "PAY-S" } });

        (await client.SendAsync(Requests.SuspendPolicy, new { input = new { policyId = id, reason = "Investigation" } }))
            .Data("suspendPolicy").GetProperty("status").GetString().Should().Be("SUSPENDED");
        (await client.SendAsync(Requests.ReinstatePolicy, new { input = new { policyId = id, reason = "Cleared" } }))
            .Data("reinstatePolicy").GetProperty("status").GetString().Should().Be("ACTIVE");
    }

    [Fact]
    public async Task Get_by_id_and_number_search_by_customer_and_status_and_customers_see_only_their_own()
    {
        var customerId = Guid.NewGuid();
        var client = factory.GraphQL();
        var policy = await IssueAsync(client, Requests.IssueInput(customerId: customerId));
        await IssueAsync(client, Requests.IssueInput(customerId: customerId));
        var id = policy.GetProperty("id").GetGuid();
        var number = policy.GetProperty("policyNumber").GetString();

        (await client.SendAsync(Requests.GetPolicy, new { id })).Data("policy").GetProperty("policyNumber").GetString().Should().Be(number);
        (await client.SendAsync(Requests.GetPolicyByNumber, new { n = number!.ToLowerInvariant() })).Data("policyByNumber")
            .GetProperty("id").GetGuid().Should().Be(id);

        var page = (await client.SendAsync(Requests.SearchPolicies,
            new { filter = new { customerId, status = "PENDING_PAYMENT" }, pagination = new { page = 1, pageSize = 1 } })).Data("policies");
        page.GetProperty("totalCount").GetInt32().Should().Be(2);
        page.GetProperty("items").GetArrayLength().Should().Be(1);

        // A customer token: own policy visible, someone else's is not.
        (await factory.GraphQL(customerId: customerId).SendAsync(Requests.GetPolicy, new { id })).Data("policy").ValueKind
            .Should().Be(JsonValueKind.Object);
        (await factory.GraphQL(customerId: Guid.NewGuid()).SendAsync(Requests.GetPolicy, new { id })).Data("policy").ValueKind
            .Should().Be(JsonValueKind.Null);

        // Another tenant sees nothing.
        (await factory.GraphQL(tenantId: Guid.NewGuid()).SendAsync(Requests.GetPolicy, new { id })).Data("policy").ValueKind
            .Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Endorsement_is_approved_by_someone_else_and_changes_the_policy()
    {
        factory.Clock.UtcNow = Jan1;
        var requester = Guid.NewGuid();
        var approver = Guid.NewGuid();
        var id = (await IssueAsync(factory.GraphQL())).GetProperty("id").GetGuid();

        var create = new
        {
            input = new
            {
                policyId = id,
                endorsementType = "BENEFICIARY_CHANGE",
                effectiveDate = "2027-02-01",
                reason = "Marriage",
                changes = new { beneficiaries = new[] { new { fullName = "Spouse Doe", relationship = "SPOUSE", allocationPercentage = 100m } } },
            },
        };
        var endorsement = (await factory.GraphQL(userId: requester).SendAsync(Requests.CreateEndorsement, create)).Data("createEndorsement");
        endorsement.GetProperty("status").GetString().Should().Be("PENDING_APPROVAL");
        endorsement.GetProperty("previousValues").GetProperty("beneficiaries").GetArrayLength().Should().Be(2);
        var endorsementId = endorsement.GetProperty("id").GetGuid();

        (await factory.GraphQL(userId: requester).SendAsync(Requests.CreateEndorsement, create)).Extension("reason")
            .Should().Be("endorsement.pending_exists");
        (await factory.GraphQL(userId: requester).SendAsync(Requests.ApproveEndorsement, new { input = new { endorsementId } }))
            .Extension("reason").Should().Be("endorsement.self_approval");

        var approved = (await factory.GraphQL(userId: approver).SendAsync(Requests.ApproveEndorsement, new { input = new { endorsementId } }))
            .Data("approveEndorsement");
        approved.GetProperty("status").GetString().Should().Be("APPROVED");

        var policy = (await factory.GraphQL().SendAsync(Requests.GetPolicy, new { id })).Data("policy");
        policy.GetProperty("beneficiaries").EnumerateArray().Select(b => b.GetProperty("fullName").GetString()).Should().Equal("Spouse Doe");
        policy.GetProperty("history").EnumerateArray().Last().GetProperty("action").GetString().Should().Be("ENDORSED");
    }

    [Fact]
    public async Task Renewal_issues_a_new_policy_linked_to_the_previous_one()
    {
        factory.Clock.UtcNow = Jan1;
        var client = factory.GraphQL();
        var id = (await IssueAsync(client)).GetProperty("id").GetGuid();
        await client.SendAsync(Requests.ActivatePolicy, new { input = new { policyId = id, paymentReference = "PAY-R" } });

        var renewal = (await client.SendAsync(Requests.CreateRenewal, new { input = new { policyId = id, premiumAmount = 1300m } }))
            .Data("createRenewal");
        renewal.GetProperty("status").GetString().Should().Be("OFFERED");
        renewal.GetProperty("effectiveDate").GetString().Should().Be("2028-01-01");

        (await client.SendAsync(Requests.CreateRenewal, new { input = new { policyId = id } })).Extension("reason").Should().Be("renewal.exists");

        var completed = (await client.SendAsync(Requests.ApproveRenewal, new { input = new { renewalId = renewal.GetProperty("id").GetGuid() } }))
            .Data("approveRenewal");
        completed.GetProperty("status").GetString().Should().Be("COMPLETED");

        var renewed = (await client.SendAsync(Requests.GetPolicy, new { id = completed.GetProperty("renewedPolicyId").GetGuid() })).Data("policy");
        renewed.GetProperty("previousPolicyId").GetGuid().Should().Be(id);
        renewed.GetProperty("channel").GetString().Should().Be("RENEWAL");
        renewed.GetProperty("premiumAmount").GetDecimal().Should().Be(1300m);
        renewed.GetProperty("beneficiaries").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task Lifecycle_job_activates_on_the_effective_date_and_expires_after_the_term()
    {
        var client = factory.GraphQL();
        try
        {
            factory.Clock.UtcNow = Jan1;
            var id = (await IssueAsync(client, Requests.IssueInput(effectiveDate: "2027-02-01", expirationDate: "2027-03-31")))
                .GetProperty("id").GetGuid();
            (await client.SendAsync(Requests.ActivatePolicy, new { input = new { policyId = id, paymentReference = "PAY-J" } }))
                .Data("activatePolicy").GetProperty("status").GetString().Should().Be("PENDING_ACTIVATION");

            factory.Clock.UtcNow = new DateTime(2027, 2, 1, 0, 5, 0, DateTimeKind.Utc);
            await factory.LifecycleJob.RunOnceAsync(default);
            (await StatusOf(client, id)).Should().Be("ACTIVE");

            factory.Clock.UtcNow = new DateTime(2027, 3, 31, 23, 0, 0, DateTimeKind.Utc);
            await factory.LifecycleJob.RunOnceAsync(default);
            (await StatusOf(client, id)).Should().Be("ACTIVE");

            factory.Clock.UtcNow = new DateTime(2027, 4, 1, 0, 5, 0, DateTimeKind.Utc);
            await factory.LifecycleJob.RunOnceAsync(default);
            await factory.LifecycleJob.RunOnceAsync(default); // retry-safe
            (await StatusOf(client, id)).Should().Be("EXPIRED");
        }
        finally
        {
            factory.Clock.UtcNow = Jan1;
        }
    }

    private static async Task<string?> StatusOf(GraphQLClient client, Guid id) =>
        (await client.SendAsync(Requests.GetPolicy, new { id })).Data("policy").GetProperty("status").GetString();
}
