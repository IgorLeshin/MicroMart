using System.Net.Http.Json;
using System.Text.Json;
using Json.Schema;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Order.Application;
using Order.Infrastructure;

namespace Order.Api.Tests;

// docs/06-api-and-event-conventions.md: "the publisher validates what it sends" -
// proves the actual outbox payload CreateOrderHandler builds is valid
// against docs/api/events/schemas/reserve-stock.v1.json, not just that
// Inventory's parser happens to accept whatever Order currently sends.
public sealed class ReserveStockContractTests(OrderApiFactory factory) : IClassFixture<OrderApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly JsonSchema Schema = JsonSchema.FromText(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Contracts", "reserve-stock.v1.json")));

    [Fact]
    public async Task CreateOrder_QueuesAReserveStockCommand_ThatMatchesItsSchema()
    {
        var token = TestJwt.CreateAccessToken(Guid.CreateVersion7());
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var productId = Guid.CreateVersion7();
        factory.BasketClient.SeedBasket($"Bearer {token}", new BasketLine(productId, 2));
        factory.CatalogClient.Seed(new CatalogProductSummary(productId, "Mug", 9.99m, "EUR", IsVisible: true));
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.CreateVersion7().ToString());

        var response = await client.PostAsync("/api/v1/orders", content: null);
        var order = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var orderId = order.GetProperty("id").GetGuid();

        var payload = await GetOutboxPayloadAsync(orderId);

        using var payloadDocument = JsonDocument.Parse(payload);
        var result = Schema.Evaluate(payloadDocument.RootElement, new EvaluationOptions { RequireFormatValidation = true });

        result.IsValid.ShouldBeTrue(string.Join("; ", (result.Details ?? []).SelectMany(d => d.Errors?.Values ?? Enumerable.Empty<string>())));
    }

    private async Task<string> GetOutboxPayloadAsync(Guid orderId)
    {
        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
        return await context.Database
            .SqlQuery<string>($"SELECT payload AS \"Value\" FROM outbox_messages WHERE key = {orderId.ToString()}")
            .SingleAsync();
    }
}
