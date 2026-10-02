using NetArchTest.Rules;

namespace Payment.ArchitectureTests;

// Enforces the layer-dependency rule from ADR-0017: Domain <- Application <- Infrastructure/Api.
public class LayeringTests
{
    private const string DomainNamespace = "Payment.Domain";
    private const string ApplicationNamespace = "Payment.Application";
    private const string InfrastructureNamespace = "Payment.Infrastructure";
    private const string ApiNamespace = "Payment.Api";

    [Fact]
    public void Domain_ShouldNot_DependOn_OtherLayers()
    {
        var result = Types.InAssembly(typeof(Payment.Domain.OrderPayment).Assembly)
            .That().ResideInNamespace(DomainNamespace)
            .ShouldNot().HaveDependencyOnAny(ApplicationNamespace, InfrastructureNamespace, ApiNamespace)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(FailingTypes(result));
    }

    // Polly stays in Infrastructure: handlers see outcomes, not exceptions.
    [Fact]
    public void Application_ShouldNot_DependOn_InfrastructureApiOrPolly()
    {
        var result = Types.InAssembly(typeof(Payment.Application.AssemblyMarker).Assembly)
            .That().ResideInNamespace(ApplicationNamespace)
            .ShouldNot().HaveDependencyOnAny(InfrastructureNamespace, ApiNamespace, "Polly")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(FailingTypes(result));
    }

    [Fact]
    public void Infrastructure_ShouldNot_DependOn_Api()
    {
        var result = Types.InAssembly(typeof(Payment.Infrastructure.AssemblyMarker).Assembly)
            .That().ResideInNamespace(InfrastructureNamespace)
            .ShouldNot().HaveDependencyOnAny(ApiNamespace)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(FailingTypes(result));
    }

    private static string FailingTypes(TestResult result) =>
        result.FailingTypeNames is null ? string.Empty : string.Join(", ", result.FailingTypeNames);
}
