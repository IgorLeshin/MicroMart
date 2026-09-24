using NetArchTest.Rules;

namespace Basket.ArchitectureTests;

// Enforces the layer-dependency rule from ADR-0017: Domain <- Application <- Infrastructure/Api.
public class LayeringTests
{
    private const string DomainNamespace = "Basket.Domain";
    private const string ApplicationNamespace = "Basket.Application";
    private const string InfrastructureNamespace = "Basket.Infrastructure";
    private const string ApiNamespace = "Basket.Api";

    [Fact]
    public void Domain_ShouldNot_DependOn_OtherLayers()
    {
        var result = Types.InAssembly(typeof(Basket.Domain.CustomerBasket).Assembly)
            .That().ResideInNamespace(DomainNamespace)
            .ShouldNot().HaveDependencyOnAny(ApplicationNamespace, InfrastructureNamespace, ApiNamespace)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(FailingTypes(result));
    }

    [Fact]
    public void Application_ShouldNot_DependOn_InfrastructureOrApi()
    {
        var result = Types.InAssembly(typeof(Basket.Application.AssemblyMarker).Assembly)
            .That().ResideInNamespace(ApplicationNamespace)
            .ShouldNot().HaveDependencyOnAny(InfrastructureNamespace, ApiNamespace)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(FailingTypes(result));
    }

    [Fact]
    public void Infrastructure_ShouldNot_DependOn_Api()
    {
        var result = Types.InAssembly(typeof(Basket.Infrastructure.AssemblyMarker).Assembly)
            .That().ResideInNamespace(InfrastructureNamespace)
            .ShouldNot().HaveDependencyOnAny(ApiNamespace)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(FailingTypes(result));
    }

    private static string FailingTypes(TestResult result) =>
        result.FailingTypeNames is null ? string.Empty : string.Join(", ", result.FailingTypeNames);
}
