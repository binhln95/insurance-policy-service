using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using PolicyService.Domain.Policies;
using PolicyService.Infrastructure.Messaging;

namespace PolicyService.IntegrationTests.Api;

/// <summary>Quotation's and Payment's events, as SQS delivers them, through the real processor (inbox de-duplication included).</summary>
[Collection(ApiCollection.Name)]
public sealed class IntegrationEventTests(PolicyApiFactory factory)
{
    private static string Envelope(Guid eventId, string eventType, string source, object data, bool snsWrapped = false)
    {
        var envelope = JsonSerializer.Serialize(new
        {
            eventId,
            eventType,
            schemaVersion = 1,
            occurredAt = DateTime.UtcNow,
            source,
            tenantId = PolicyApiFactory.DefaultTenant,
            correlationId = "corr-" + eventId,
            data,
        });
        return snsWrapped ? JsonSerializer.Serialize(new { Type = "Notification", Message = envelope }) : envelope;
    }

    /// <summary>Quotation's ApplicationApprovedDomainEvent, as its EventEnvelope serializes it.</summary>
    private static object Approved(Guid applicationId) => new
    {
        applicationId,
        applicationNumber = "APP-00000042",
        quotationId = Guid.NewGuid(),
        quoteNumber = "QUO-00000042",
        customerId = Guid.NewGuid(),
        productId = Guid.NewGuid(),
        productVersionId = Guid.NewGuid(),
        planId = Guid.NewGuid(),
        coverageCodes = new[] { "HOSPITAL", "DENTAL" },
        coverageStartDate = "2027-01-01",
        coverageEndDate = "2027-12-31",
        totalPremium = 1830.50m,
        currency = "SGD",
        paymentFrequency = "SEMI_ANNUAL",
        underwritingReference = Guid.NewGuid().ToString(),
    };

    private async Task<Policy?> PolicyOfApplication(Guid applicationId)
    {
        await using var scope = factory.Scope();
        return await factory.Db(scope).Policies.AsNoTracking().SingleOrDefaultAsync(p => p.ApplicationId == applicationId);
    }

    [Fact]
    public async Task ApplicationApproved_issues_one_policy_whatever_the_redeliveries()
    {
        var applicationId = Guid.NewGuid();
        var body = Envelope(Guid.NewGuid(), "ApplicationApproved", "quotation", Approved(applicationId), snsWrapped: true);

        (await factory.EventProcessor.ProcessAsync(body, default)).Should().Be(ProcessingOutcome.Processed);
        (await factory.EventProcessor.ProcessAsync(body, default)).Should().Be(ProcessingOutcome.Duplicate);

        // A replay with a new eventId (e.g. Quotation republished) is recognised by the application id.
        var replay = Envelope(Guid.NewGuid(), "ApplicationApproved", "quotation", Approved(applicationId));
        (await factory.EventProcessor.ProcessAsync(replay, default)).Should().Be(ProcessingOutcome.Ignored);

        var policy = await PolicyOfApplication(applicationId);
        policy.Should().NotBeNull();
        policy!.Channel.Should().Be(IssuanceChannel.Event);
        policy.Status.Should().Be(PolicyStatus.PendingPayment);
        policy.PaymentFrequency.Should().Be(PaymentFrequency.SemiAnnual);
        policy.PremiumAmount.Should().Be(1830.50m);
        policy.Coverages.Select(c => c.CoverageCode).Should().BeEquivalentTo(["HOSPITAL", "DENTAL"]);
        policy.Policyholder.CustomerId.Should().Be(policy.CustomerId);
    }

    [Fact]
    public async Task ApplicationApproved_from_another_source_is_rejected_and_issues_nothing()
    {
        var applicationId = Guid.NewGuid();
        var body = Envelope(Guid.NewGuid(), "ApplicationApproved", "somebody-else", Approved(applicationId));

        (await factory.EventProcessor.ProcessAsync(body, default)).Should().Be(ProcessingOutcome.Rejected);
        (await PolicyOfApplication(applicationId)).Should().BeNull();
    }

    [Fact]
    public async Task PaymentConfirmed_activates_an_issued_policy_once()
    {
        factory.Clock.UtcNow = new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        var applicationId = Guid.NewGuid();
        await factory.EventProcessor.ProcessAsync(Envelope(Guid.NewGuid(), "ApplicationApproved", "quotation", Approved(applicationId)), default);
        var policy = (await PolicyOfApplication(applicationId))!;

        var payment = Envelope(Guid.NewGuid(), "PaymentConfirmed", "payment",
            new { policyId = policy.Id.Value, paymentId = "PAY-9001", amount = 305.08m, currency = "SGD" });
        (await factory.EventProcessor.ProcessAsync(payment, default)).Should().Be(ProcessingOutcome.Processed);

        var wrongCurrency = Envelope(Guid.NewGuid(), "PaymentConfirmed", "payment",
            new { policyId = policy.Id.Value, paymentId = "PAY-9002", amount = 1m, currency = "USD" });
        (await factory.EventProcessor.ProcessAsync(wrongCurrency, default)).Should().Be(ProcessingOutcome.Rejected);

        (await PolicyOfApplication(applicationId))!.Status.Should().Be(PolicyStatus.Active);
    }

    [Fact]
    public async Task Unknown_events_are_recorded_as_ignored()
    {
        (await factory.EventProcessor.ProcessAsync(Envelope(Guid.NewGuid(), "QuotationAccepted", "quotation", new { }), default))
            .Should().Be(ProcessingOutcome.Ignored);
    }
}
