using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using PolicyService.Application.Common.Behaviors;
using PolicyService.Application.Features.Policies.Common;

namespace PolicyService.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        services.AddMediatR(config =>
        {
            config.RegisterServicesFromAssembly(assembly);

            // Order matters: outermost first.
            config.AddOpenBehavior(typeof(LoggingBehavior<,>));
            config.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });

        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);
        services.AddOptions<PolicyServiceOptions>().BindConfiguration(PolicyServiceOptions.SectionName);
        services.AddScoped<PolicyIssuer>();

        return services;
    }
}
