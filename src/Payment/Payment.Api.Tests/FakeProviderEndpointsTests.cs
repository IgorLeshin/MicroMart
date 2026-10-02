using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Payment.Application;
using Payment.Domain;

namespace Payment.Api.Tests;

// One host shared by these tests, and the setting is process-wide state:
// xUnit runs tests of one class sequentially, and every test that switches
// the mode sets what it needs first.
public sealed class FakeProviderEndpointsTests(LocalPaymentApiFactory factory) : IClassFixture<LocalPaymentApiFactory>
{
    [Fact]
    public async Task Get_WithCustomerToken_ReturnsForbidden()
    {
        using var client = factory.CreateClientAs("customer1", "customer");

        (await client.GetAsync("/api/v1/fake-provider")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Put_WithCustomerToken_ReturnsForbidden()
    {
        using var client = factory.CreateClientAs("customer1", "customer");

        (await client.PutAsJsonAsync("/api/v1/fake-provider", new { mode = "Succeed" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Put_ThenGet_ReturnsTheNewSettings()
    {
        using var client = factory.CreateClientAs("admin1", "admin");

        var put = await client.PutAsJsonAsync("/api/v1/fake-provider", new { mode = "Random", failureRate = 0.25 });
        var current = await client.GetFromJsonAsync<SettingsDto>("/api/v1/fake-provider");

        put.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await put.Content.ReadFromJsonAsync<SettingsDto>()).ShouldBe(new SettingsDto("Random", 0.25));
        current.ShouldBe(new SettingsDto("Random", 0.25));
    }

    [Fact]
    public async Task Put_WithoutFailureRate_UsesTheDefault()
    {
        using var client = factory.CreateClientAs("admin1", "admin");

        var put = await client.PutAsJsonAsync("/api/v1/fake-provider", new { mode = "Timeout" });

        (await put.Content.ReadFromJsonAsync<SettingsDto>()).ShouldBe(new SettingsDto("Timeout", 0.5));
    }

    [Theory]
    [InlineData("""{ "mode": "Explode" }""")]
    [InlineData("""{ "mode": "succeed" }""")]
    [InlineData("""{ "failureRate": 0.5 }""")]
    [InlineData("""{ "mode": "Random", "failureRate": 1.5 }""")]
    public async Task Put_WithInvalidSettings_ReturnsValidationProblemAndKeepsTheOldOnes(string body)
    {
        using var client = factory.CreateClientAs("admin1", "admin");
        await client.PutAsJsonAsync("/api/v1/fake-provider", new { mode = "Decline" });

        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        var response = await client.PutAsync("/api/v1/fake-provider", content);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<ProblemDto>())!.Code.ShouldBe("payment.fake_provider.invalid_settings");
        (await client.GetFromJsonAsync<SettingsDto>("/api/v1/fake-provider"))!.Mode.ShouldBe("Decline");
    }

    // The switch reaches the next charge (the host started with Decline).
    [Fact]
    public async Task Put_ChangesWhatTheNextChargeDoes()
    {
        using var client = factory.CreateClientAs("admin1", "admin");
        await client.PutAsJsonAsync("/api/v1/fake-provider", new { mode = "Succeed" });
        var orderId = Guid.CreateVersion7();

        using (var scope = factory.Services.CreateScope())
        {
            var outcome = await scope.ServiceProvider.GetRequiredService<ChargePaymentHandler>()
                .HandleAsync(new ChargePaymentCommand(Guid.CreateVersion7(), orderId, Money.Create(10m, "EUR")));
            outcome.ShouldBe(ChargePaymentOutcome.Succeeded);
        }
    }

    private sealed record SettingsDto(string Mode, double FailureRate);

    private sealed record ProblemDto(string Code);
}
