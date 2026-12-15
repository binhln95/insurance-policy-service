using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PolicyService.Domain.Endorsements;
using PolicyService.Domain.Policies;
using PolicyService.Domain.Renewals;
using PolicyService.Infrastructure.Persistence.Converters;

namespace PolicyService.Infrastructure.Persistence.Configurations;

/// <summary>
/// policies ─┬─< policy_insured_parties
///           ├─< policy_beneficiaries
///           ├─< policy_coverages
///           ├─< policy_history       (append-only)
///           └─< policy_documents
/// Every child belongs to the policy aggregate and is loaded with it. Cross-service ids are plain references.
/// </summary>
internal sealed class PolicyConfiguration : IEntityTypeConfiguration<Policy>
{
    public void Configure(EntityTypeBuilder<Policy> builder)
    {
        builder.ToTable("policies", t =>
        {
            t.HasCheckConstraint("ck_policies_status", EnumCheck.In<PolicyStatus>("status"));
            t.HasCheckConstraint("ck_policies_channel", EnumCheck.In<IssuanceChannel>("channel"));
            t.HasCheckConstraint("ck_policies_payment_frequency", EnumCheck.In<PaymentFrequency>("payment_frequency"));
            t.HasCheckConstraint("ck_policies_period", "effective_date < expiration_date");
            t.HasCheckConstraint("ck_policies_premium", "premium_amount > 0");
        });
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.PolicyNumber).HasMaxLength(50);
        builder.Property(p => p.ApplicationNumber).HasMaxLength(30);
        builder.Property(p => p.UnderwritingReference).HasMaxLength(100);
        builder.Property(p => p.IssuedBy).HasMaxLength(100);
        builder.Property(p => p.PremiumAmount).HasPrecision(18, 2);
        builder.Property(p => p.Currency).HasMaxLength(3);
        builder.Property(p => p.PaymentReference).HasMaxLength(100);
        builder.Property(p => p.CancellationReason).HasMaxLength(1000);
        builder.Property(p => p.IdempotencyKey).HasMaxLength(100);
        builder.Property(p => p.Policyholder).HasColumnName("policyholder").HasColumnType("jsonb")
            .HasConversion(new JsonValueConverter<PolicyholderSnapshot>(), new JsonValueComparer<PolicyholderSnapshot>());

        builder.Ignore(p => p.Period);
        builder.Ignore(p => p.IsFinal);

        // Business document 8.1 constraints.
        builder.HasIndex(p => p.PolicyNumber).IsUnique().HasDatabaseName(PolicyDbContext.PolicyNumberIndex);
        builder.HasIndex(p => new { p.TenantId, p.ApplicationId }).IsUnique()
            .HasFilter("application_id IS NOT NULL")
            .HasDatabaseName(PolicyDbContext.ApplicationIndex);
        builder.HasIndex(p => new { p.TenantId, p.IdempotencyKey }).IsUnique()
            .HasFilter("idempotency_key IS NOT NULL")
            .HasDatabaseName(PolicyDbContext.IdempotencyIndex);
        builder.HasIndex(p => new { p.TenantId, p.PreviousPolicyId }).IsUnique()
            .HasFilter("previous_policy_id IS NOT NULL")
            .HasDatabaseName(PolicyDbContext.PreviousPolicyIndex);
        builder.HasIndex(p => new { p.TenantId, p.CustomerId }).HasDatabaseName("ix_policies_tenant_id_customer_id");
        builder.HasIndex(p => new { p.TenantId, p.Status }).HasDatabaseName("ix_policies_tenant_id_status");
        builder.HasIndex(p => new { p.Status, p.EffectiveDate, p.ExpirationDate }).HasDatabaseName("ix_policies_status_period");

        builder.OwnsMany(p => p.InsuredParties, party =>
        {
            party.ToTable("policy_insured_parties");
            party.WithOwner().HasForeignKey("PolicyId");
            party.HasKey(i => i.Id);
            party.Property(i => i.Id).ValueGeneratedNever();
            party.Property(i => i.FullName).HasMaxLength(255);
            party.Property(i => i.Gender).HasMaxLength(20);
            party.Property(i => i.IdentificationNumber).HasMaxLength(100);
            party.Property(i => i.Relationship).HasMaxLength(50);
            party.HasIndex("PolicyId");
        });
        builder.Navigation(p => p.InsuredParties).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(p => p.Beneficiaries, beneficiary =>
        {
            beneficiary.ToTable("policy_beneficiaries", t => t.HasCheckConstraint(
                "ck_policy_beneficiaries_allocation", "allocation_percentage > 0 AND allocation_percentage <= 100"));
            beneficiary.WithOwner().HasForeignKey("PolicyId");
            beneficiary.HasKey(b => b.Id);
            beneficiary.Property(b => b.Id).ValueGeneratedNever();
            beneficiary.Property(b => b.FullName).HasMaxLength(255);
            beneficiary.Property(b => b.Relationship).HasMaxLength(50);
            beneficiary.Property(b => b.IdentificationNumber).HasMaxLength(100);
            beneficiary.Property(b => b.AllocationPercentage).HasPrecision(5, 2);
            beneficiary.HasIndex("PolicyId");
        });
        builder.Navigation(p => p.Beneficiaries).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(p => p.Coverages, coverage =>
        {
            coverage.ToTable("policy_coverages");
            coverage.WithOwner().HasForeignKey("PolicyId");
            coverage.HasKey(c => c.Id);
            coverage.Property(c => c.Id).ValueGeneratedNever();
            coverage.Property(c => c.CoverageCode).HasMaxLength(50);
            coverage.Property(c => c.CoverageName).HasMaxLength(255);
            coverage.Property(c => c.SumInsured).HasPrecision(18, 2);
            coverage.Property(c => c.PremiumAmount).HasPrecision(18, 2);
            coverage.Property(c => c.Currency).HasMaxLength(3);
            coverage.HasIndex("PolicyId");
        });
        builder.Navigation(p => p.Coverages).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(p => p.History, history =>
        {
            history.ToTable("policy_history", t =>
            {
                t.HasCheckConstraint("ck_policy_history_new_status", EnumCheck.In<PolicyStatus>("new_status"));
                t.HasCheckConstraint("ck_policy_history_previous_status", $"previous_status IS NULL OR {EnumCheck.In<PolicyStatus>("previous_status")}");
            });
            history.WithOwner().HasForeignKey("PolicyId");
            history.HasKey(h => h.Id);
            history.Property(h => h.Id).ValueGeneratedNever();
            history.Property(h => h.Action).HasMaxLength(100);
            history.Property(h => h.Reason).HasMaxLength(1000);
            history.Property(h => h.PerformedBy).HasMaxLength(100);
            history.Property(h => h.Changes).HasColumnType("jsonb")
                .HasConversion(new JsonValueConverter<Dictionary<string, string>>(), new JsonValueComparer<Dictionary<string, string>>());
            history.HasIndex("PolicyId");
        });
        builder.Navigation(p => p.History).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(p => p.Documents, document =>
        {
            document.ToTable("policy_documents");
            document.WithOwner().HasForeignKey("PolicyId");
            document.HasKey(d => d.Id);
            document.Property(d => d.Id).ValueGeneratedNever();
            document.Property(d => d.DocumentType).HasMaxLength(50);
            document.Property(d => d.StorageKey).HasMaxLength(500);
            document.Property(d => d.FileName).HasMaxLength(255);
            document.HasIndex("PolicyId", nameof(PolicyDocument.DocumentType), nameof(PolicyDocument.DocumentVersion)).IsUnique()
                .HasDatabaseName("ux_policy_documents_policy_id_type_version");
        });
        builder.Navigation(p => p.Documents).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

/// <summary>policy_endorsements (business document 8.5): previous and new values as jsonb.</summary>
internal sealed class EndorsementConfiguration : IEntityTypeConfiguration<PolicyEndorsement>
{
    public void Configure(EntityTypeBuilder<PolicyEndorsement> builder)
    {
        builder.ToTable("policy_endorsements", t =>
        {
            t.HasCheckConstraint("ck_policy_endorsements_status", EnumCheck.In<EndorsementStatus>("status"));
            t.HasCheckConstraint("ck_policy_endorsements_endorsement_type", EnumCheck.In<EndorsementType>("endorsement_type"));
        });
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.EndorsementNumber).HasMaxLength(50);
        builder.Property(e => e.PolicyNumber).HasMaxLength(50);
        builder.Property(e => e.Reason).HasMaxLength(1000);
        builder.Property(e => e.RejectionReason).HasMaxLength(1000);
        builder.Property(e => e.RequestedBy).HasMaxLength(100);
        builder.Property(e => e.DecidedBy).HasMaxLength(100);
        builder.Property(e => e.PreviousValues).HasColumnType("jsonb")
            .HasConversion(new JsonValueConverter<EndorsementChanges>(), new JsonValueComparer<EndorsementChanges>());
        builder.Property(e => e.NewValues).HasColumnType("jsonb")
            .HasConversion(new JsonValueConverter<EndorsementChanges>(), new JsonValueComparer<EndorsementChanges>());

        builder.HasIndex(e => e.EndorsementNumber).IsUnique().HasDatabaseName(PolicyDbContext.EndorsementNumberIndex);
        // At most one endorsement waits for approval per policy, so its previous values stay accurate.
        builder.HasIndex(e => new { e.TenantId, e.PolicyId }).IsUnique()
            .HasFilter($"status = '{EnumNaming.ToSnakeCase(nameof(EndorsementStatus.PendingApproval))}'")
            .HasDatabaseName(PolicyDbContext.PendingEndorsementIndex);
        builder.HasIndex(e => new { e.TenantId, e.PolicyId, e.RequestedAt }).HasDatabaseName("ix_policy_endorsements_tenant_id_policy_id");
    }
}

internal sealed class RenewalConfiguration : IEntityTypeConfiguration<PolicyRenewal>
{
    public void Configure(EntityTypeBuilder<PolicyRenewal> builder)
    {
        builder.ToTable("policy_renewals", t => t.HasCheckConstraint("ck_policy_renewals_status", EnumCheck.In<RenewalStatus>("status")));
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.PolicyNumber).HasMaxLength(50);
        builder.Property(r => r.RenewedPolicyNumber).HasMaxLength(50);
        builder.Property(r => r.PremiumAmount).HasPrecision(18, 2);
        builder.Property(r => r.Currency).HasMaxLength(3);
        builder.Property(r => r.RequestedBy).HasMaxLength(100);
        builder.Property(r => r.DecidedBy).HasMaxLength(100);
        builder.Property(r => r.DeclineReason).HasMaxLength(1000);

        // A policy has one renewal in progress or done; declined offers may be followed by a new one.
        builder.HasIndex(r => new { r.TenantId, r.PolicyId }).IsUnique()
            .HasFilter($"status IN ('{EnumNaming.ToSnakeCase(nameof(RenewalStatus.Offered))}', '{EnumNaming.ToSnakeCase(nameof(RenewalStatus.Completed))}')")
            .HasDatabaseName(PolicyDbContext.OpenRenewalIndex);
        builder.HasIndex(r => new { r.TenantId, r.PolicyId, r.OfferedAt }).HasDatabaseName("ix_policy_renewals_tenant_id_policy_id");
    }
}
