using System.Net;
using System.Net.Http.Json;
using Inventory.Application;
using Inventory.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.Api.Tests;

public sealed class ReservationEndpointsTests(InventoryApiFactory factory) : IClassFixture<InventoryApiFactory>
{
    [Fact]
    public async Task GetReservation_WithCustomerToken_ReturnsForbidden()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("customer1", "customer"));

        var response = await client.GetAsync($"/api/v1/reservations/{Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetReservation_ForAnOrderWithoutOne_ReturnsNotFoundProblemWithCode()
    {
        using var client = AdminClient();

        var response = await client.GetAsync($"/api/v1/reservations/{Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<ProblemDto>())!.Code.ShouldBe("inventory.reservation.not_found");
    }

    // Stock set through the API, reserved through the same handler the Kafka
    // consumer uses, read back through the API.
    [Fact]
    public async Task GetReservation_AfterAReservation_ReturnsItAndStockShowsOnlyTheRemainder()
    {
        using var client = AdminClient();
        var productId = Guid.CreateVersion7();
        var orderId = Guid.CreateVersion7();
        await client.PutAsJsonAsync($"/api/v1/stock/{productId}", new { quantity = 10 });
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ReserveStockHandler>()
                .HandleAsync(new ReserveStockCommand(Guid.CreateVersion7(), orderId, [new ReservationItem(productId, 4)]));
        }

        var reservation = await client.GetFromJsonAsync<ReservationResponseDto>($"/api/v1/reservations/{orderId}");
        var stock = await client.GetFromJsonAsync<StockResponseDto>($"/api/v1/stock/{productId}");

        reservation!.OrderId.ShouldBe(orderId);
        reservation.Status.ShouldBe("Reserved");
        reservation.Items.ShouldBe([new ReservationItemResponseDto(productId, 4)]);
        stock!.Quantity.ShouldBe(6);
    }

    private HttpClient AdminClient()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken("admin1", "admin"));
        return client;
    }

    private sealed record ReservationResponseDto(Guid OrderId, string Status, List<ReservationItemResponseDto> Items);

    private sealed record ReservationItemResponseDto(Guid ProductId, int Quantity);

    private sealed record StockResponseDto(Guid ProductId, int Quantity);

    private sealed record ProblemDto(string Code);
}
