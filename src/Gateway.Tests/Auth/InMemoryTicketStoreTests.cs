using System.Security.Claims;
using global::Gateway.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Gateway.Tests.Auth;

public sealed class InMemoryTicketStoreTests
{
    [Fact]
    public async Task StoreAsync_ThenRetrieveAsync_ReturnsTheSameTicket()
    {
        var store = new InMemoryTicketStore();
        var ticket = CreateTicket("customer1");

        var key = await store.StoreAsync(ticket);
        var retrieved = await store.RetrieveAsync(key);

        retrieved.ShouldNotBeNull();
        retrieved.Principal.Identity!.Name.ShouldBe("customer1");
    }

    [Fact]
    public async Task RetrieveAsync_WithUnknownKey_ReturnsNull()
    {
        var store = new InMemoryTicketStore();

        var retrieved = await store.RetrieveAsync(Guid.CreateVersion7().ToString());

        retrieved.ShouldBeNull();
    }

    [Fact]
    public async Task RemoveAsync_ThenRetrieveAsync_ReturnsNull()
    {
        var store = new InMemoryTicketStore();
        var key = await store.StoreAsync(CreateTicket("customer1"));

        await store.RemoveAsync(key);
        var retrieved = await store.RetrieveAsync(key);

        retrieved.ShouldBeNull();
    }

    [Fact]
    public async Task RenewAsync_ReplacesTheStoredTicket()
    {
        var store = new InMemoryTicketStore();
        var key = await store.StoreAsync(CreateTicket("customer1"));

        await store.RenewAsync(key, CreateTicket("admin1"));
        var retrieved = await store.RetrieveAsync(key);

        retrieved.ShouldNotBeNull();
        retrieved.Principal.Identity!.Name.ShouldBe("admin1");
    }

    private static AuthenticationTicket CreateTicket(string name)
    {
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);
        return new AuthenticationTicket(principal, CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
