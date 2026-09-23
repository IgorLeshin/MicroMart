using Microsoft.AspNetCore.Http;

namespace Gateway.Auth;

// ADR-0014: the Gateway is the BFF, so it - not each downstream service -
// carries CSRF protection for the browser-facing surface. Only
// state-changing methods need it (GET/HEAD/OPTIONS can't mutate anything, so
// a forged one is harmless by definition), and only on the proxied API -
// /bff/login and /bff/logout are GET browser navigations already reasoned
// about separately (PR-0023).
public static class CsrfProtection
{
    // Trusts context.Request.Method as the real HTTP verb. If a future
    // feature here or downstream ever honors a method-override header
    // (X-HTTP-Method-Override or similar) to turn a GET into a mutating
    // call, that would silently bypass this check - nothing in this repo
    // does that today.
    public static bool RequiresValidation(string method, PathString path) =>
        path.StartsWithSegments("/api/v1") && IsMutating(method);

    private static bool IsMutating(string method) =>
        HttpMethods.IsPost(method) || HttpMethods.IsPut(method)
            || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method);
}
