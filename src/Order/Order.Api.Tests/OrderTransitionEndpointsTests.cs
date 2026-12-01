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
        var (saga, _) = OrderSaga.Start(order.Id, now);
        if (status is OrderStatus.Paid or OrderStatus.Completed)
        {
            order.Confirm();
            order.MarkPaid();
            saga.OnReserved(now);
            saga.OnPaymentSucceeded(now);
        }

        if (status is OrderStatus.Completed)
        {
            order.Complete();
            saga.Complete(now);
        }

        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IOrderRepository>().AddAsync(order, saga, [], Guid.CreateVersion7(), now, CancellationToken.None);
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

    // getOrderSaga (ADR-0022): the cancellation of a Paid order shows up as
    // a saga waiting for both compensations.
    [Fact]
    public async Task GetSaga_ByAnAdmin_ShowsWhatTheSagaWaitsFor()
    {
        var order = await SeedAsync(Guid.CreateVersion7(), OrderStatus.Paid);
        using var admin = ClientFor(Guid.CreateVersion7(), "admin");
        await admin.PostAsync($"/api/v1/orders/{order.Id}/cancel", null);

        var saga = await admin.GetFromJsonAsync<SagaResponse>($"/api/v1/orders/{order.Id}/saga");

        saga!.OrderId.ShouldBe(order.Id);
        saga.State.ShouldBe("Compensating");
        saga.ReleasePending.ShouldBeTrue();
        saga.RefundPending.ShouldBeTrue();
    }

    [Fact]
    public async Task GetSaga_ByTheOwner_IsForbidden()
    {
        var userId = Guid.CreateVersion7();
        var order = await SeedAsync(userId, OrderStatus.Created);
        using var client = ClientFor(userId);

        var response = await client.GetAsync($"/api/v1/orders/{order.Id}/saga");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetSaga_OfAnUnknownOrder_IsNotFound()
    {
        using var admin = ClientFor(Guid.CreateVersion7(), "admin");

        var response = await admin.GetAsync($"/api/v1/orders/{Guid.CreateVersion7()}/saga");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<ProblemResponse>())!.Code.ShouldBe("order.not_found");
    }

    private sealed record SagaResponse(Guid OrderId, string State, bool ReleasePending, bool RefundPending);

    private sealed record OrderResponse(Guid Id, string Status, string? CancellationReason);

    private sealed record ProblemResponse(string Code);
}
