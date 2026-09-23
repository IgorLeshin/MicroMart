using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace Gateway.Auth;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/bff");

        // GET, not POST: these are full-page browser navigations (the SPA does
        // `window.location = '/bff/login'`, not a fetch/XHR call), not
        // state-changing API actions, so the CSRF protection that will guard
        // the proxied /api/v1 routes doesn't apply here.
        group.MapGet("/login", (string? returnUrl) =>
            Results.Challenge(
                new AuthenticationProperties { RedirectUri = LocalUrl.OrDefault(returnUrl) },
                [OpenIdConnectDefaults.AuthenticationScheme]));

        // Signs out of both the local cookie session and, via the OIDC
        // handler's sign-out redirect, Keycloak's own SSO session - otherwise
        // logging out of MicroMart would silently leave the user still logged
        // into Keycloak, and a later /bff/login would re-authenticate them
        // without ever showing a login form.
        group.MapGet("/logout", (string? returnUrl) =>
            Results.SignOut(
                new AuthenticationProperties { RedirectUri = LocalUrl.OrDefault(returnUrl) },
                [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]));

        // Deliberately not behind .RequireAuthorization(): the SPA polls this
        // to learn its own auth state, so an anonymous caller gets a 200 with
        // isAuthenticated: false, not a 401/redirect-to-login.
        group.MapGet("/user", (ClaimsPrincipal user) =>
        {
            if (user.Identity?.IsAuthenticated != true)
            {
                return Results.Ok(new UserInfoResponse(false, null, []));
            }

            var username = user.FindFirst("preferred_username")?.Value ?? user.Identity.Name;
            var roles = user.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray();
            return Results.Ok(new UserInfoResponse(true, username, roles));
        });

        return app;
    }
}

public sealed record UserInfoResponse(bool IsAuthenticated, string? Username, string[] Roles);
