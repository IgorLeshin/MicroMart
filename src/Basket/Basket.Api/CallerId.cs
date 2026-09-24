using System.Security.Claims;

namespace Basket.Api;

// Every basket endpoint requires authentication (BasketEndpoints.MapBasketEndpoints
// -> RequireAuthorization()), and every Keycloak-issued access token carries a
// `sub` claim by spec - if it's ever missing, something already went wrong
// upstream of this call, so this deliberately throws (-> 500) rather than
// quietly defaulting to some other value that would let one user's request
// silently touch a different (wrong) basket.
public static class CallerId
{
    public static Guid From(ClaimsPrincipal caller)
    {
        var sub = caller.FindFirst("sub")?.Value
            ?? throw new InvalidOperationException("Authenticated caller is missing the 'sub' claim.");
        return Guid.Parse(sub);
    }
}
