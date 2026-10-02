using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Order.Application;
using Order.Domain;
using Order.Infrastructure;

namespace Order.Api.Tests;

// cancelOrder / completeOrder (order.openapi.yaml, FR-ORD-05/06).
public sealed class OrderTransitionEndpointsTests(OrderApiFactory factory) : IClassFixture<OrderApiFactory>
{
    private async Task<CustomerOrder> SeedAsync(Guid userId, OrderStatus status)
    {
        var now = DateTimeOffset.UtcNow;
        var order = CustomerOrder.Create(userId, [new OrderItem(Guid.CreateVersion7(), "Mug", 1, Money.Create(9.99m, "EUR"))], now);
        if (status is OrderStatus.Paid or OrderStatus.Completed)
        {
            order.Confirm();
            order.MarkPaid();
        }

        if (status is OrderStatus.Completed)
        {
            order.Complete();
        }

        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IOrderRepository>()
            .AddAsync(order, OrderEvents.Created(order, now), now, CancellationToken.None);
        return order;
    }

    private HttpClient ClientFor(Guid userId, params string[] roles)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestJwt.CreateAccessToken(userId, roles));
        return client;
    }

    [Fact]
    public async Task Cancel_ByTheOwner_ReturnsTheCancelledOrderWithItsReason()
    {
        var userId = Guid.CreateVersion7();
        var order = await SeedAsync(userId, OrderStatus.Created);
        using var client = ClientFor(userId);

        var response = await client.PostAsync($"/api/v1/orders/{order.Id}/cancel", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<OrderResponse>();
        body!.Status.ShouldBe("Cancelled");
        body.CancellationReason.ShouldBe("CustomerRequest");
    }

    [Fact]
    public async Task Cancel_Twice_ReturnsOkBothTimes()
    {
        var userId = Guid.CreateVersion7();
        var order = await SeedAsync(userId, OrderStatus.Created);
        using var client = ClientFor(userId);

        await client.PostAsync($"/api/v1/orders/{order.Id}/cancel", null);
        var second = await client.PostAsync($"/api/v1/orders/{order.Id}/cancel", null);

        second.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Cancel_ByAnotherCustomer_IsNotFound()
    {
        var order = await SeedAsync(Guid.CreateVersion7(), OrderStatus.Created);
        using var client = ClientFor(Guid.CreateVersion7());

        var response = await client.PostAsync($"/api/v1/orders/{order.Id}/cancel", null);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cancel_ByAnAdmin_WorksOnAnyOrder()
    {
        var order = await SeedAsync(Guid.CreateVersion7(), OrderStatus.Paid);
        using var client = ClientFor(Guid.CreateVersion7(), "admin");

        var response = await client.PostAsync($"/api/v1/orders/{order.Id}/cancel", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Cancel_ACompletedOrder_IsAConflictWithItsCode()
    {
        var userId = Guid.CreateVersion7();
        var order = await SeedAsync(userId, OrderStatus.Completed);
        using var client = ClientFor(userId);

        var response = await client.PostAsync($"/api/v1/orders/{order.Id}/cancel", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<ProblemResponse>())!.Code.ShouldBe("order.status.invalid_transition");
    }

    [Fact]
    public async Task Complete_ByACustomer_IsForbidden()
    {
        var userId = Guid.CreateVersion7();
        var order = await SeedAsync(userId, OrderStatus.Paid);
        using var client = ClientFor(userId);

        var response = await client.PostAsync($"/api/v1/orders/{order.Id}/complete", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Complete_APaidOrder_ByAnAdmin_ReturnsCompleted()
    {
        var order = await SeedAsync(Guid.CreateVersion7(), OrderStatus.Paid);
        using var client = ClientFor(Guid.CreateVersion7(), "admin");

        var response = await client.PostAsync($"/api/v1/orders/{order.Id}/complete", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<OrderResponse>())!.Status.ShouldBe("Completed");
    }

    [Fact]
    public async Task Complete_ACreatedOrder_IsAConflict()
    {
        var order = await SeedAsync(Guid.CreateVersion7(), OrderStatus.Created);
        using var client = ClientFor(Guid.CreateVersion7(), "admin");

        var response = await client.PostAsync($"/api/v1/orders/{order.Id}/complete", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task GetOrder_OfAnActiveOrder_HasANullCancellationReason()
    {
        var userId = Guid.CreateVersion7();
        var order = await SeedAsync(userId, OrderStatus.Created);
        using var client = ClientFor(userId);

        var body = await client.GetFromJsonAsync<OrderResponse>($"/api/v1/orders/{order.Id}");

        body!.Status.ShouldBe("Created");
        body.CancellationReason.ShouldBeNull();
    }

    private sealed record OrderResponse(Guid Id, string Status, string? CancellationReason);

    private sealed record ProblemResponse(string Code);
}
