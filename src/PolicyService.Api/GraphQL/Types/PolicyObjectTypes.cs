using HotChocolate.ApolloFederation.Types;
using HotChocolate.Resolvers;
using MediatR;
using PolicyService.Api.Auth;
using PolicyService.Application.Common.Interfaces;
using PolicyService.Application.Common.Models;
using PolicyService.Application.Features.Policies;
using PolicyService.Application.Features.Policies.Common;
using PolicyService.Domain.Endorsements;
using PolicyService.Domain.Policies;

namespace PolicyService.Api.GraphQL.Types;

/// <summary>
/// GraphQL <c>Policy</c>: a federation entity keyed by <c>id</c>, so other subgraphs can reference policies. Requires
/// <c>policy:read</c>; reads of personal data (policyholder, insured parties, beneficiaries) are audited.
/// </summary>
public sealed class PolicyObjectType : ObjectType<PolicyDto>
{
    protected override void Configure(IObjectTypeDescriptor<PolicyDto> descriptor)
    {
        descriptor.Name("Policy");
        descriptor.Description("An insurance contract: its contractual snapshots, status and audit trail.");
        descriptor.Authorize(Permissions.Read);
        descriptor.Key("id").ResolveReferenceWith(_ => ResolveReferenceAsync(default, default!, default));

        descriptor.Field(p => p.Status).Description("Current lifecycle status.");
        descriptor.Field(p => p.EffectiveDate).Description("Coverage starts at the beginning of this date (business time zone).");
        descriptor.Field(p => p.ExpirationDate).Description("Coverage ends at the end of this date (business time zone).");
        descriptor.Field(p => p.PaymentRequired).Description("Product rule at issuance: payment must be confirmed before activation.");
        descriptor.Field(p => p.UnderwritingReference).Description("The underwriting decision or case that approved the application.");
        descriptor.Field(p => p.PreviousPolicyId).Description("For a renewal: the policy it continues.");
        descriptor.Field(p => p.History).Description("Audit trail: issuance, status changes and endorsements, oldest first.");

        descriptor.Field(p => p.Policyholder).Description("Snapshot taken at issuance (or by an endorsement). Personal data: reads are audited.")
            .Use(AuditSensitiveRead);
        descriptor.Field(p => p.InsuredParties).Description("Personal data: reads are audited.").Use(AuditSensitiveRead);
        descriptor.Field(p => p.Beneficiaries).Description("Personal data: reads are audited.").Use(AuditSensitiveRead);
    }

    private static Task<PolicyDto?> ResolveReferenceAsync(Guid id, [Service] ISender sender, CancellationToken cancellationToken) =>
        sender.Send(new GetPolicyQuery(id), cancellationToken);

    /// <summary>Business document 13: policy information is sensitive; record who read personal data.</summary>
    private static FieldDelegate AuditSensitiveRead(FieldDelegate next) => async context =>
    {
        await next(context);
        var parent = context.Parent<PolicyDto>();
        context.Services.GetRequiredService<ILoggerFactory>().CreateLogger("PolicyService.Audit")
            .LogInformation("Sensitive data read: user {UserId} read {Field} of policy {PolicyId} (tenant {TenantId}).",
                context.Services.GetRequiredService<ICurrentUser>().UserId ?? "unknown", context.Selection.Field.Name, parent.Id, parent.TenantId);
    };
}

public sealed class PolicyholderObjectType : ObjectType<PolicyholderSnapshot>
{
    protected override void Configure(IObjectTypeDescriptor<PolicyholderSnapshot> descriptor) => descriptor.Name("Policyholder");
}

public sealed class InsuredPartyObjectType : ObjectType<InsuredPartyDto>
{
    protected override void Configure(IObjectTypeDescriptor<InsuredPartyDto> descriptor) => descriptor.Name("PolicyInsuredParty");
}

public sealed class BeneficiaryObjectType : ObjectType<BeneficiaryDto>
{
    protected override void Configure(IObjectTypeDescriptor<BeneficiaryDto> descriptor) => descriptor.Name("PolicyBeneficiary");
}

public sealed class CoverageObjectType : ObjectType<CoverageDto>
{
    protected override void Configure(IObjectTypeDescriptor<CoverageDto> descriptor) => descriptor.Name("PolicyCoverage");
}

public sealed class PolicyHistoryObjectType : ObjectType<PolicyHistoryDto>
{
    protected override void Configure(IObjectTypeDescriptor<PolicyHistoryDto> descriptor)
    {
        descriptor.Name("PolicyHistoryEntry");
        descriptor.Field(h => h.PerformedBy).Description("Identity user id, or system / event:<source> for automated changes.");
    }
}

public sealed class PolicyDocumentObjectType : ObjectType<PolicyDocumentDto>
{
    protected override void Configure(IObjectTypeDescriptor<PolicyDocumentDto> descriptor)
    {
        descriptor.Name("PolicyDocument");
        descriptor.Field(d => d.StorageKey).Description("S3 object key of the file.");
    }
}

public sealed class KeyValueObjectType : ObjectType<KeyValueDto>
{
    protected override void Configure(IObjectTypeDescriptor<KeyValueDto> descriptor) => descriptor.Name("PolicyKeyValue");
}

public sealed class PolicyPageObjectType : ObjectType<PagedResult<PolicyDto>>
{
    protected override void Configure(IObjectTypeDescriptor<PagedResult<PolicyDto>> descriptor)
    {
        descriptor.Name("PolicyPage");
        descriptor.Ignore(p => p.Map<object>(default!));
    }
}

public sealed class EndorsementObjectType : ObjectType<EndorsementDto>
{
    protected override void Configure(IObjectTypeDescriptor<EndorsementDto> descriptor)
    {
        descriptor.Name("PolicyEndorsement");
        descriptor.Description("A controlled change to an issued policy, with the values before and after.");
        descriptor.Authorize(Permissions.Read);
        descriptor.Field(e => e.PreviousValues).Description("The policy's values of the changed parts when the endorsement was requested.");
        descriptor.Field(e => e.NewValues).Description("The requested values. Parts left null are unchanged.");
    }
}

public sealed class EndorsementValuesObjectType : ObjectType<EndorsementChanges>
{
    protected override void Configure(IObjectTypeDescriptor<EndorsementChanges> descriptor)
    {
        descriptor.Name("EndorsementValues");
        descriptor.Ignore(c => c.IsEmpty);
    }
}

public sealed class InsuredPartyValuesObjectType : ObjectType<InsuredPartyDetails>
{
    protected override void Configure(IObjectTypeDescriptor<InsuredPartyDetails> descriptor) => descriptor.Name("InsuredPartyValues");
}

public sealed class BeneficiaryValuesObjectType : ObjectType<BeneficiaryDetails>
{
    protected override void Configure(IObjectTypeDescriptor<BeneficiaryDetails> descriptor) => descriptor.Name("BeneficiaryValues");
}

public sealed class CoverageValuesObjectType : ObjectType<CoverageDetails>
{
    protected override void Configure(IObjectTypeDescriptor<CoverageDetails> descriptor) => descriptor.Name("CoverageValues");
}

public sealed class RenewalObjectType : ObjectType<RenewalDto>
{
    protected override void Configure(IObjectTypeDescriptor<RenewalDto> descriptor)
    {
        descriptor.Name("PolicyRenewal");
        descriptor.Description("An offer to continue a policy for a following period. Approving it issues a new linked policy.");
        descriptor.Authorize(Permissions.Read);
        descriptor.Field(r => r.RenewedPolicyId).Description("The renewal policy, once approved.");
    }
}

// Input types get a Policy prefix: other subgraphs (Quotation) define differently shaped types of the same name, and the
// supergraph has one namespace.

public sealed class PolicyInsuredPartyInputType : InputObjectType<InsuredPartyInput>
{
    protected override void Configure(IInputObjectTypeDescriptor<InsuredPartyInput> descriptor) => descriptor.Name("PolicyInsuredPartyInput");
}

public sealed class PolicyBeneficiaryInputType : InputObjectType<BeneficiaryInput>
{
    protected override void Configure(IInputObjectTypeDescriptor<BeneficiaryInput> descriptor) => descriptor.Name("PolicyBeneficiaryInput");
}

public sealed class PolicyCoverageInputType : InputObjectType<CoverageInput>
{
    protected override void Configure(IInputObjectTypeDescriptor<CoverageInput> descriptor) => descriptor.Name("PolicyCoverageInput");
}
