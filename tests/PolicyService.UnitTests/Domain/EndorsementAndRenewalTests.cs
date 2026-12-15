using FluentAssertions;
using PolicyService.Domain.Common;
using PolicyService.Domain.Endorsements;
using PolicyService.Domain.Policies;
using PolicyService.Domain.Renewals;
using static PolicyService.UnitTests.Domain.TestData;

namespace PolicyService.UnitTests.Domain;

public class EndorsementAndRenewalTests
{
    private static readonly EndorsementChanges NewBeneficiaries = new(Beneficiaries: [new BeneficiaryDetails("New Person", "parent", 100)]);

    [Fact]
    public void An_endorsement_records_previous_values_and_changes_nothing_until_approved()
    {
        var policy = Active();

        var endorsement = PolicyEndorsement.Request(policy, "END-1", EndorsementType.BeneficiaryChange, NewBeneficiaries,
            Start.AddDays(30), "Marriage", "agent-1", Now);

        endorsement.Status.Should().Be(EndorsementStatus.PendingApproval);
        endorsement.PreviousValues.Beneficiaries.Should().HaveCount(2);
        endorsement.PreviousValues.Coverages.Should().BeNull();
        policy.Beneficiaries.Should().HaveCount(2);
    }

    [Fact]
    public void Approval_applies_the_change_records_history_and_requires_another_person()
    {
        var policy = Active();
        var endorsement = PolicyEndorsement.Request(policy, "END-1", EndorsementType.BeneficiaryChange, NewBeneficiaries,
            Start.AddDays(30), "Marriage", "agent-1", Now);

        endorsement.Invoking(e => e.Approve(policy, "agent-1", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("endorsement.self_approval");

        endorsement.Approve(policy, "manager-1", Now);

        endorsement.Status.Should().Be(EndorsementStatus.Approved);
        policy.Beneficiaries.Should().ContainSingle(b => b.FullName == "New Person" && b.AllocationPercentage == 100);
        policy.History.Last().Action.Should().Be("ENDORSED");
        policy.DomainEvents.OfType<PolicyEndorsedDomainEvent>().Single().ChangedParts.Should().Equal("BENEFICIARIES");
        endorsement.Invoking(e => e.Reject("late", "manager-2", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("endorsement.already_decided");
    }

    [Fact]
    public void Changes_must_match_the_endorsement_type_and_keep_invariants()
    {
        var policy = Active();

        FluentActions.Invoking(() => PolicyEndorsement.Request(policy, "END-1", EndorsementType.PremiumAdjustment, NewBeneficiaries,
                Start, "x", "a", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("endorsement.changes_mismatch");

        FluentActions.Invoking(() => PolicyEndorsement.Request(policy, "END-1", EndorsementType.BeneficiaryChange,
                new EndorsementChanges(Beneficiaries: [new BeneficiaryDetails("Half", "child", 50)]), Start, "x", "a", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("beneficiary.allocation_total_invalid");

        FluentActions.Invoking(() => PolicyEndorsement.Request(policy, "END-1", EndorsementType.PremiumAdjustment,
                new EndorsementChanges(PremiumAmount: 1500m), End.AddDays(1), "x", "a", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("endorsement.effective_date_invalid");
    }

    [Fact]
    public void A_cancelled_policy_cannot_be_endorsed()
    {
        var policy = Active();
        policy.Cancel("Request", Start, "admin", Now);

        FluentActions.Invoking(() => PolicyEndorsement.Request(policy, "END-1", EndorsementType.PremiumAdjustment,
                new EndorsementChanges(PremiumAmount: 1500m), Start, "x", "a", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("policy.not_endorsable");
    }

    [Fact]
    public void A_renewal_defaults_to_the_following_term_and_issues_a_linked_policy()
    {
        var policy = Active();

        var renewal = PolicyRenewal.Offer(policy, premiumAmount: 1300m, null, null, "agent-1", Now);
        renewal.EffectiveDate.Should().Be(End.AddDays(1));
        renewal.ExpirationDate.Should().Be(End.AddDays(1).AddDays(End.DayNumber - Start.DayNumber));

        var renewed = Policy.Issue(renewal.IssuanceFor(policy, paymentRequired: true, "manager-1"), "POL-2027-000002", Now);
        renewal.Complete(renewed, "manager-1", Now);

        renewed.PreviousPolicyId.Should().Be(policy.Id.Value);
        renewed.Channel.Should().Be(IssuanceChannel.Renewal);
        renewed.PremiumAmount.Should().Be(1300m);
        renewed.Coverages.Select(c => c.CoverageCode).Should().Equal(policy.Coverages.Select(c => c.CoverageCode));
        renewal.Status.Should().Be(RenewalStatus.Completed);
        renewal.RenewedPolicyNumber.Should().Be("POL-2027-000002");
    }

    [Fact]
    public void Only_active_or_expired_policies_can_be_renewed()
    {
        FluentActions.Invoking(() => PolicyRenewal.Offer(Issued(), null, null, null, "a", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("renewal.not_eligible");
    }
}
