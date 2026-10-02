using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Payment.Api.Tests;

// FR-PAY-01: the default fake provider behavior comes from the environment.
// A typo there must stop the service, not leave it charging in some other
// mode than the one E2E (or a person) expects. The check runs before any
// database or broker is touched, so no containers are needed.
public sealed class StartupConfigurationTests
{
    [Theory]
    [InlineData("Payment:FakeProvider:Mode", "Explode")]
    [InlineData("Payment:FakeProvider:FailureRate", "1.5")]
    public void InvalidFakeProviderSetting_FailsTheStart(string key, string value)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Payment", "Host=unused;Database=unused");
            builder.UseSetting("Authentication:Keycloak:Authority", TestJwt.Issuer);
            builder.UseSetting("Authentication:Keycloak:PublicIssuer", TestJwt.Issuer);
            builder.UseSetting("Kafka:BootstrapServers", "localhost:0");
            builder.UseSetting(key, value);
        });

        var exception = Should.Throw<InvalidOperationException>(() => factory.CreateClient());

        exception.Message.ShouldContain("Payment:FakeProvider");
    }
}
