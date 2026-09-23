using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Gateway.Auth;

// Keeps the session cookie itself small (an opaque key only) while the real
// ClaimsPrincipal and tokens (SaveTokens = true) stay server-side - the BFF
// pattern ADR-0014 calls for: tokens never reach the browser, not even
// inside an encrypted cookie payload.
// In-memory only (03-architecture-overview.md: "Gateway - sessions in
// memory or Redis"): a Gateway restart signs everyone out. Acceptable for a
// single-instance walking skeleton; revisit if Gateway ever scales out.
public sealed class InMemoryTicketStore : ITicketStore
{
    private readonly ConcurrentDictionary<string, AuthenticationTicket> _tickets = new();

    public Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        var key = Guid.CreateVersion7().ToString();
        _tickets[key] = ticket;
        return Task.FromResult(key);
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        _tickets[key] = ticket;
        return Task.CompletedTask;
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        _tickets.TryGetValue(key, out var ticket);
        return Task.FromResult(ticket);
    }

    public Task RemoveAsync(string key)
    {
        _tickets.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}
