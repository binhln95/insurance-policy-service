using System.Reflection;
using FluentAssertions;
using NetArchTest.Rules;

namespace PolicyService.UnitTests.Architecture;

/// <summary>Enforces the Clean Architecture dependency rule: dependencies only point inwards.</summary>
public class LayerDependencyTests
{
    private const string ApplicationNs = "PolicyService.Application";
    private const string InfrastructureNs = "PolicyService.Infrastructure";
    private const string ApiNs = "PolicyService.Api";

    private static readonly Assembly DomainAssembly = typeof(PolicyService.Domain.Common.IDomainEvent).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(PolicyService.Application.DependencyInjection).Assembly;
    private static readonly Assembly InfrastructureAssembly = typeof(PolicyService.Infrastructure.DependencyInjection).Assembly;

    [Fact]
    public void Domain_does_not_depend_on_other_layers_or_frameworks()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(ApplicationNs, InfrastructureNs, ApiNs, "MediatR", "FluentValidation", "Microsoft.EntityFrameworkCore")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(Failing(result));
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_api()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(InfrastructureNs, ApiNs, "Microsoft.EntityFrameworkCore", "Npgsql", "HotChocolate", "Amazon")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(Failing(result));
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_api()
    {
        var result = Types.InAssembly(InfrastructureAssembly).ShouldNot().HaveDependencyOn(ApiNs).GetResult();

        result.IsSuccessful.Should().BeTrue(Failing(result));
    }

    [Fact]
    public void Handlers_are_sealed()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .That().HaveNameEndingWith("Handler")
            .Should().BeSealed()
            .GetResult();

        result.IsSuccessful.Should().BeTrue(Failing(result));
    }

    private static string Failing(TestResult result) =>
        "violations: " + string.Join(", ", result.FailingTypeNames ?? []);
}
