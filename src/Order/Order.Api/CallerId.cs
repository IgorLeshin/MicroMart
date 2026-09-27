using System.Security.Claims;

namespace Order.Api;

// Every order endpoint requires authentication, and every Keycloak-issued
// access token carries a `sub` claim by spec - if it's ever missing,
// something already went wrong upstream, so this deliberately throws (->
// 500) rather than defaulting to a value that could touch the wrong user's
// orders. Same as Basket.Api.CallerId.
public static class CallerId
{
    public static Guid From(ClaimsPrincipal caller)
    {
        var sub = caller.FindFirst("sub")?.Value
            ?? throw new InvalidOperationException("Authenticated caller is missing the 'sub' claim.");
        return Guid.Parse(sub);
    }
}
