using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Order.Application;
using Order.Infrastructure;

namespace Order.Api.Tests;

// FR-ORD-04 under the conditions a plain sequential repeat does not cover:
// a failure between the steps, concurrent requests, another user's key.
public sealed class CreateOrderIdempotencyTests(OrderApiFactory factory) : IClassFixture<OrderApiFactory>
{
    [Fact]
    public async Task WhenTheKeyCannotBeWritten_NoOrderIsLeftBehind_AndTheRetryCreatesExactlyOne()
    {
        var key = Guid.CreateVersion7();
        using var client = Client(Guid.CreateVersion7(), key, out var token);
        SeedBasket(token);

        // Stands in for a crash between saving the order and saving the key.
        await ExecuteSqlAsync(
            $"""
            CREATE FUNCTION fail_key_insert() RETURNS trigger AS $$
            BEGIN
                IF NEW.idempotency_key = '{key}' THEN RAISE EXCEPTION 'simulated crash'; END IF;
                RETURN NEW;
            END $$ LANGUAGE plpgsql;
            CREATE TRIGGER fail_key_insert BEFORE INSERT ON order_idempotency_keys
                FOR EACH ROW EXECUTE FUNCTION fail_key_insert();
            """);
        try
        {
            var failed = await client.PostAsync("/api/v1/orders", content: null);
            failed.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        }
        finally
        {
            await ExecuteSqlAsync("DROP TRIGGER fail_key_insert ON order_idempotency_keys; DROP FUNCTION fail_key_insert();");
        }

        (await OrderIdsAsync(client)).ShouldBeEmpty();
        var retried = await client.PostAsync("/api/v1/orders", content: null);
        (await OrderIdsAsync(client)).ShouldBe([await IdOfAsync(retried)]);
    }

    [Fact]
    public async Task ConcurrentRequestsWithTheSameKey_CreateOneOrder_AndBothReturnIt()
    {
        using var client = Client(Guid.CreateVersion7(), Guid.CreateVersion7(), out var token);
        SeedBasket(token);

        // Neither request continues until both have looked the key up and
        // found nothing.
        var waiting = 0;
        var bothArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        factory.BasketClient.OnGetBasket(token, () =>
        {
            if (Interlocked.Increment(ref waiting) == 2)
            {
                bothArrived.SetResult();
            }

            return bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(30));
        });

        var responses = await Task.WhenAll(
            client.PostAsync("/api/v1/orders", content: null), client.PostAsync("/api/v1/orders", content: null));

        var orderId = await IdOfAsync(responses[0]);
        (await IdOfAsync(responses[1])).ShouldBe(orderId);
        (await OrderIdsAsync(client)).ShouldBe([orderId]);
    }

    [Fact]
    public async Task WhenAConcurrentRequestAlreadyEmptiedTheBasket_TheOrderIsReturnedInsteadOfBasketEmpty()
    {
        using var client = Client(Guid.CreateVersion7(), Guid.CreateVersion7(), out var token);
        SeedBasket(token);

        // The second request starts and finishes while the first one is
        // between the key lookup and the basket read.
        HttpResponseMessage? winner = null;
        var calls = 0;
        factory.BasketClient.OnGetBasket(token, async () =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                winner = await client.PostAsync("/api/v1/orders", content: null);
            }
        });

        var loser = await client.PostAsync("/api/v1/orders", content: null);

        (await IdOfAsync(loser)).ShouldBe(await IdOfAsync(winner!));
    }

    [Fact]
    public async Task TheSameKeyFromAnotherUser_CreatesThatUsersOwnOrder()
    {
        var key = Guid.CreateVersion7();
        using var owner = Client(Guid.CreateVersion7(), key, out var ownerToken);
        using var stranger = Client(Guid.CreateVersion7(), key, out var strangerToken);
        SeedBasket(ownerToken);
        SeedBasket(strangerToken);

        var ownersOrder = await IdOfAsync(await owner.PostAsync("/api/v1/orders", content: null));
        var strangersOrder = await IdOfAsync(await stranger.PostAsync("/api/v1/orders", content: null));

        strangersOrder.ShouldNotBe(ownersOrder);
        (await OrderIdsAsync(owner)).ShouldBe([ownersOrder]);
        (await OrderIdsAsync(stranger)).ShouldBe([strangersOrder]);
    }

    private HttpClient Client(Guid userId, Guid idempotencyKey, out string bearerToken)
    {
        var accessToken = TestJwt.CreateAccessToken(userId);
        bearerToken = $"Bearer {accessToken}";
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        client.DefaultRequestHeaders.Add("Idempotency-Key", idempotencyKey.ToString());
        return client;
    }

    private void SeedBasket(string bearerToken)
    {
        var productId = Guid.CreateVersion7();
        factory.CatalogClient.Seed(new CatalogProductSummary(productId, "Mug", 9.99m, "EUR", IsVisible: true));
        factory.BasketClient.SeedBasket(bearerToken, new BasketLine(productId, 1));
    }

    // Plain ADO.NET: ExecuteSqlRaw would treat the braces as parameters.
    private async Task ExecuteSqlAsync(string sql)
    {
        using var scope = factory.Services.CreateScope();
        var connection = scope.ServiceProvider.GetRequiredService<OrderDbContext>().Database.GetDbConnection();
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<Guid> IdOfAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<List<Guid>> OrderIdsAsync(HttpClient client)
    {
        var page = await client.GetFromJsonAsync<JsonElement>("/api/v1/orders");
        return page.GetProperty("items").EnumerateArray().Select(o => o.GetProperty("id").GetGuid()).ToList();
    }
}
