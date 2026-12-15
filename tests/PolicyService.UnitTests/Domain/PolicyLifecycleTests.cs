using FluentAssertions;
using PolicyService.Domain.Common;
using PolicyService.Domain.Policies;
using static PolicyService.UnitTests.Domain.TestData;

namespace PolicyService.UnitTests.Domain;

public class PolicyLifecycleTests
{
    [Fact]
    public void Issue_snapshots_the_contract_and_waits_for_payment_when_the_product_requires_it()
    {
        var policy = Issued(paymentRequired: true);

        policy.Status.Should().Be(PolicyStatus.PendingPayment);
        policy.Currency.Should().Be("USD");
        policy.Coverages.Select(c => c.CoverageCode).Should().Equal("HOSPITAL", "DENTAL");
        policy.Beneficiaries.Sum(b => b.AllocationPercentage).Should().Be(100);
        policy.InsuredParties.Single().Relationship.Should().Be("SELF");
        policy.History.Single().Should().Match<PolicyHistoryEntry>(h =>
            h.Action == "ISSUED" && h.PreviousStatus == PolicyStatus.PendingIssuance && h.NewStatus == PolicyStatus.PendingPayment);
        policy.DomainEvents.Single().Should().BeOfType<PolicyIssuedDomainEvent>()
            .Which.Should().Match<PolicyIssuedDomainEvent>(e => e.PaymentRequired && e.Status == PolicyStatus.PendingPayment);
    }

    [Fact]
    public void Issue_without_payment_requirement_waits_for_activation()
    {
        Issued(paymentRequired: false).Status.Should().Be(PolicyStatus.PendingActivation);
    }

    [Theory]
    [InlineData(50, 40)]
    [InlineData(60, 60)]
    public void Beneficiary_allocations_must_total_100(decimal first, decimal second)
    {
        var act = () => Policy.Issue(Terms(beneficiaries:
            [new BeneficiaryDetails("A", "child", first), new BeneficiaryDetails("B", "child", second)]), "POL-1", Now);

        act.Should().Throw<DomainException>().Which.Code.Should().Be("beneficiary.allocation_total_invalid");
    }

    [Fact]
    public void Issue_rejects_missing_or_duplicate_coverages_and_an_inverted_period()
    {
        FluentActions.Invoking(() => Policy.Issue(Terms(coverages: []), "POL-1", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("coverage.required");
        FluentActions.Invoking(() => Policy.Issue(Terms(coverages: [new("A"), new("a")]), "POL-1", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("coverage.duplicate");
        FluentActions.Invoking(() => new PolicyPeriod(End, Start))
            .Should().Throw<DomainException>().Which.Code.Should().Be("policy.period_invalid");
    }

    [Fact]
    public void A_policy_waiting_for_payment_cannot_be_activated()
    {
        var policy = Issued(paymentRequired: true);

        policy.Invoking(p => p.Activate(Start, "admin", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("policy.payment_required");
    }

    [Fact]
    public void Payment_on_or_after_the_effective_date_activates_and_is_idempotent()
    {
        var policy = Issued(paymentRequired: true);

        policy.ConfirmPayment("PAY-1", Start, "event:payment", Now).Should().BeTrue();
        policy.ConfirmPayment("PAY-1", Start, "event:payment", Now).Should().BeFalse();

        policy.Status.Should().Be(PolicyStatus.Active);
        policy.DomainEvents.Select(e => e.GetType().Name).Should()
            .EndWith(["PolicyPaymentConfirmedDomainEvent", "PolicyActivatedDomainEvent"]);
    }

    [Fact]
    public void Payment_before_the_effective_date_leaves_the_policy_pending_activation_until_the_job_activates_it()
    {
        var policy = Issued(paymentRequired: true);

        policy.ConfirmPayment("PAY-1", Start.AddDays(-10), null, Now);
        policy.Status.Should().Be(PolicyStatus.PendingActivation);

        policy.ActivateIfDue(Start.AddDays(-1), Now).Should().BeFalse();
        policy.ActivateIfDue(Start, Now).Should().BeTrue();
        policy.Status.Should().Be(PolicyStatus.Active);
    }

    [Fact]
    public void Cancellation_needs_a_reason_and_a_date_in_the_period_and_is_final()
    {
        var policy = Active();

        policy.Invoking(p => p.Cancel(" ", Start, "admin", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("policy.cancellation_reason_required");
        policy.Invoking(p => p.Cancel("Customer request", End.AddDays(1), "admin", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("policy.cancellation_date_invalid");

        policy.Cancel("Customer request", new DateOnly(2027, 6, 30), "admin", Now);

        policy.Status.Should().Be(PolicyStatus.Cancelled);
        policy.CancellationEffectiveDate.Should().Be(new DateOnly(2027, 6, 30));
        policy.DomainEvents.Single().Should().BeOfType<PolicyCancelledDomainEvent>();

        // Invariant 1: a cancelled policy cannot be activated.
        policy.Invoking(p => p.Activate(Start, "admin", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("policy.not_activatable");
    }

    [Fact]
    public void Suspension_and_reinstatement()
    {
        var policy = Active();

        policy.Suspend("Investigation", "admin", Now);
        policy.Status.Should().Be(PolicyStatus.Suspended);
        policy.Invoking(p => p.Suspend("again", "admin", Now)).Should().Throw<DomainException>();

        policy.Reinstate("Cleared", Start.AddDays(10), "admin", Now);
        policy.Status.Should().Be(PolicyStatus.Active);
    }

    [Fact]
    public void Reinstatement_after_the_term_ended_is_refused()
    {
        var policy = Active();
        policy.Suspend("Investigation", "admin", Now);

        policy.Invoking(p => p.Reinstate("Cleared", End.AddDays(1), "admin", Now))
            .Should().Throw<DomainException>().Which.Code.Should().Be("policy.term_ended");
    }

    [Fact]
    public void Expiration_happens_after_the_end_of_the_expiration_date_and_never_returns_to_active()
    {
        var policy = Active();

        policy.ExpireIfDue(End, Now).Should().BeFalse();
        policy.ExpireIfDue(End.AddDays(1), Now).Should().BeTrue();
        policy.ExpireIfDue(End.AddDays(2), Now).Should().BeFalse();

        policy.Status.Should().Be(PolicyStatus.Expired);
        policy.Invoking(p => p.Activate(End, "admin", Now)).Should().Throw<DomainException>();
    }

    [Fact]
    public void A_long_suspension_lapses()
    {
        var policy = Active();
        policy.Suspend("Non-payment", "admin", Now);

        policy.LapseIfDue(Start.AddDays(30), suspendedDays: 90, Now.AddDays(30)).Should().BeFalse();
        policy.LapseIfDue(Start.AddDays(91), suspendedDays: 90, Now.AddDays(91)).Should().BeTrue();

        policy.Status.Should().Be(PolicyStatus.Lapsed);
        policy.DomainEvents.OfType<PolicyLapsedDomainEvent>().Should().ContainSingle();
    }

    [Fact]
    public void Documents_are_versioned_per_type()
    {
        var policy = Active();

        policy.AddDocument("schedule", "k1", "a.pdf", Now, "sys", Now).DocumentVersion.Should().Be(1);
        policy.AddDocument("SCHEDULE", "k2", "b.pdf", Now, "sys", Now).DocumentVersion.Should().Be(2);
        policy.AddDocument("certificate", "k3", "c.pdf", Now, "sys", Now).DocumentVersion.Should().Be(1);
    }
}
