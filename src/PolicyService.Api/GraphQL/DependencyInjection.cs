using PolicyService.Api.GraphQL.Errors;
using PolicyService.Api.GraphQL.Types;

namespace PolicyService.Api.GraphQL;

public static class DependencyInjection
{
    public static IServiceCollection AddGraphQLApi(this IServiceCollection services, IHostEnvironment environment)
    {
        services
            .AddGraphQLServer()
            // Apollo Federation v2 subgraph: the gateway (insurance-graphql-gateway) composes it into the supergraph.
            .AddApolloFederation()
            .AddQueryType<Query>()
            .AddMutationType<Mutation>()
            .AddType<PolicyObjectType>()
            .AddType<PolicyholderObjectType>()
            .AddType<InsuredPartyObjectType>()
            .AddType<BeneficiaryObjectType>()
            .AddType<CoverageObjectType>()
            .AddType<PolicyHistoryObjectType>()
            .AddType<PolicyDocumentObjectType>()
            .AddType<KeyValueObjectType>()
            .AddType<PolicyPageObjectType>()
            .AddType<EndorsementObjectType>()
            .AddType<EndorsementValuesObjectType>()
            .AddType<InsuredPartyValuesObjectType>()
            .AddType<BeneficiaryValuesObjectType>()
            .AddType<CoverageValuesObjectType>()
            .AddType<RenewalObjectType>()
            .AddType<PolicyInsuredPartyInputType>()
            .AddType<PolicyBeneficiaryInputType>()
            .AddType<PolicyCoverageInputType>()
            .AddAuthorization()
            .AddErrorFilter<ApplicationErrorFilter>()
            .ModifyRequestOptions(options => options.IncludeExceptionDetails = environment.IsDevelopment());

        return services;
    }
}
