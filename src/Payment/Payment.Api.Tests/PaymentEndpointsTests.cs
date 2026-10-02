using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Payment.Application;
using Payment.Domain;

namespace Payment.Api.Tests;

public sealed class PaymentEndpointsTests(DefaultPaymentApiFactory factory) : IClassFixture<DefaultPaymentApiFactory>
{
    [Fact]
    public async Task GetPayment_WithoutToken_ReturnsUnauthorized()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/v1/payments/{Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetPayment_WithCustomerToken_ReturnsForbidden()
    {
        using var client = factory.CreateClientAs("customer1", "customer");

        var response = await client.GetAsync($"/api/v1/payments/{Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetPayment_ForAnOrderWithoutOne_ReturnsNotFoundProblemWithCode()
    {
        using var client = factory.CreateClientAs("admin1", "admin");

        var response = await client.GetAsync($"/api/v1/payments/{Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<ProblemDto>())!.Code.ShouldBe("payment.not_found");
    }

    // Charged through the same handler the Kafka consumer uses; the host is
    // configured with Mode=Decline, so this also proves the startup setting
    // reaches the fake provider.
    [Fact]
    public async Task GetPayment_AfterADeclinedCharge_ReturnsTheFailedPayment()
    {
        var orderId = Guid.CreateVersion7();
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ChargePaymentHandler>()
                .HandleAsync(new ChargePaymentCommand(Guid.CreateVersion7(), orderId, Money.Create(10m, "EUR")));
        }

        using var client = factory.CreateClientAs("admin1", "admin");
        var payment = await client.GetFromJsonAsync<PaymentResponseDto>($"/api/v1/payments/{orderId}");

        payment!.OrderId.ShouldBe(orderId);
        payment.Status.ShouldBe("Failed");
        payment.FailureReason.ShouldBe("Declined");
        payment.Amount.ShouldBe(new MoneyResponseDto("10.00", "EUR"));
    }

    // Default environments: the switch does not exist, even for an admin.
    [Fact]
    public async Task FakeProvider_WhenRuntimeOverrideIsOff_ReturnsNotFound()
    {
        using var client = factory.CreateClientAs("admin1", "admin");

        (await client.GetAsync("/api/v1/fake-provider")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.PutAsJsonAsync("/api/v1/fake-provider", new { mode = "Succeed" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private sealed record PaymentResponseDto(Guid OrderId, string Status, string? FailureReason, MoneyResponseDto Amount);

    private sealed record MoneyResponseDto(string Amount, string Currency);

    private sealed record ProblemDto(string Code);
}
