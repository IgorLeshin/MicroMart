using System.Net.Http.Headers;
using System.Security.Claims;
using Gateway.Auth;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Yarp.ReverseProxy.Transforms;

var builder = WebApplication.CreateBuilder(args);

var keycloakAuthority = builder.Configuration["Authentication:Keycloak:Authority"]
    ?? throw new InvalidOperationException("Authentication:Keycloak:Authority is not configured.");
var keycloakInternalBaseUrl = builder.Configuration["Authentication:Keycloak:InternalBaseUrl"]
    ?? throw new InvalidOperationException("Authentication:Keycloak:InternalBaseUrl is not configured.");
var keycloakPublicBaseUrl = builder.Configuration["Authentication:Keycloak:PublicBaseUrl"]
    ?? throw new InvalidOperationException("Authentication:Keycloak:PublicBaseUrl is not configured.");
var keycloakClientId = builder.Configuration["Authentication:Keycloak:ClientId"]
    ?? throw new InvalidOperationException("Authentication:Keycloak:ClientId is not configured.");
var keycloakClientSecret = builder.Configuration["Authentication:Keycloak:ClientSecret"]
    ?? throw new InvalidOperationException("Authentication:Keycloak:ClientSecret is not configured.");

// Local variable, not DI: the store has no dependencies of its own, and
// AddCookie's configuration delegate runs before the service provider that
// would otherwise resolve it is available.
var ticketStore = new InMemoryTicketStore();

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddTransforms(transformBuilderContext =>
    {
        transformBuilderContext.AddRequestTransform(async transformContext =>
        {
            // ADR-0014: Gateway is the sole authority over what Authorization
            // header a downstream service sees - a client-supplied one is
            // never forwarded as-is (a caller could otherwise hand Catalog an
            // arbitrary bearer token and impersonate anyone once JWT
            // validation exists downstream), only ever replaced with
            // Gateway's own view of the caller's identity, or removed
            // entirely for an anonymous caller.
            transformContext.ProxyRequest.Headers.Authorization = null;

            // SaveTokens (above) persists the access token inside the
            // session ticket; GetTokenAsync reads it back from there, not
            // from anything the caller sent. No refresh handling yet: a
            // token that outlives the realm's 5-minute access-token lifespan
            // (deploy/compose/keycloak/micromart-realm.json) just stops being
            // forwarded until the user logs in again - acceptable until
            // Catalog (or any service) actually validates it downstream.
            var accessToken = await transformContext.HttpContext.GetTokenAsync("access_token");
            if (accessToken is not null)
            {
                transformContext.ProxyRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            }
        });
    });

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
        options.DefaultSignOutScheme = OpenIdConnectDefaults.AuthenticationScheme;
    })
    .AddCookie(options =>
    {
        options.Cookie.Name = "mm.session";
        // Otherwise defaults to the request's PathBase at sign-in time, not
        // "/" - harmless today (Gateway has no PathBase), but fragile: any
        // future path-scoped middleware branch (or Gateway ever running
        // behind a PathBase) would silently mint a cookie scoped to that
        // sub-path instead of the whole app, the same trap this fix avoids.
        options.Cookie.Path = "/";
        // ADR-0014: the session - and the tokens SaveTokens stores alongside
        // it - never reach JavaScript, not even inside an encrypted cookie.
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        // Dev-only (NFR-SEC-05): this whole stack is plain HTTP locally (the
        // Gateway itself has no TLS termination here); SameAsRequest means
        // "Secure" the moment there is a real HTTPS front end, without a code
        // change.
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.SessionStore = ticketStore;
    })
    .AddOpenIdConnect(options =>
    {
        // Metadata discovery, JWKS, and token exchange all happen server-to-
        // server over the internal Compose network - only the browser
        // redirect needs the host Keycloak is actually published on
        // (rewritten below).
        options.Authority = keycloakAuthority;
        options.ClientId = keycloakClientId;
        options.ClientSecret = keycloakClientSecret;
        options.ResponseType = OpenIdConnectResponseType.Code;
        // Query, not the handler's default form_post: form_post's callback is
        // a cross-site POST from Keycloak's origin, which forces the
        // correlation/nonce cookies to SameSite=None - and SameSite=None
        // cookies are only accepted by real browsers if also Secure, which
        // this whole stack cannot be yet (plain HTTP everywhere, same
        // tradeoff as RequireHttpsMetadata below). Query makes the callback a
        // plain top-level GET redirect instead, which SameSite=Lax already
        // covers without needing Secure.
        options.ResponseMode = OpenIdConnectResponseMode.Query;
        options.UsePkce = true;
        options.SaveTokens = true;
        // The handler hardcodes these to SameSite=None + Secure regardless of
        // ResponseMode (always assuming the worst case, a cross-site POST
        // callback) - Query's top-level GET redirect only needs Lax, and Lax
        // doesn't require Secure, so pin both explicitly rather than relying
        // on defaults that don't actually follow from the ResponseMode change
        // above (verified empirically: switching ResponseMode alone left
        // these unchanged).
        options.NonceCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.NonceCookie.SameSite = SameSiteMode.Lax;
        options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.CorrelationCookie.SameSite = SameSiteMode.Lax;
        // Deliberately not GetClaimsFromUserInfoEndpoint: it costs an extra
        // request to an endpoint that hits the same internal-vs-public-host
        // issue as token validation did (Keycloak's UserInfo endpoint 401s a
        // token from a public-hostname login session when called over the
        // internal one) - and it's unnecessary, since the ID token already
        // carries preferred_username and (via OnTokenValidated below) roles.
        // Dev-only (NFR-SEC-05): no TLS anywhere in this stack yet, including
        // between Gateway and Keycloak.
        options.RequireHttpsMetadata = false;

        // Keycloak stamps a token's `iss` claim from the host the *browser*
        // used to reach it during that login session (here, the public
        // address), not from whatever host the backchannel token-exchange
        // call used - so a token from a real login carries the public
        // issuer, while discovery (fetched over the internal network) says
        // the internal one. Both names the same realm; accept either.
        options.TokenValidationParameters.ValidIssuers =
        [
            keycloakAuthority,
            KeycloakRedirectRewriter.ToPublicUrl(keycloakAuthority, keycloakInternalBaseUrl, keycloakPublicBaseUrl),
        ];

        Task RewriteIssuerAddress(RedirectContext context)
        {
            context.ProtocolMessage.IssuerAddress = KeycloakRedirectRewriter.ToPublicUrl(
                context.ProtocolMessage.IssuerAddress, keycloakInternalBaseUrl, keycloakPublicBaseUrl);
            return Task.CompletedTask;
        }

        options.Events = new OpenIdConnectEvents
        {
            OnRedirectToIdentityProvider = RewriteIssuerAddress,
            OnRedirectToIdentityProviderForSignOut = RewriteIssuerAddress,
            OnTokenValidated = context =>
            {
                var identity = (ClaimsIdentity)context.Principal!.Identity!;
                RealmRoleClaimsMapper.AddRealmRoles(identity, context.TokenEndpointResponse?.AccessToken);
                return Task.CompletedTask;
            },
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddAntiforgery(options =>
{
    // The SPA sends this back as a plain header (fetched once from
    // GET /bff/csrf, ADR-0014), not a hidden form field - there's no
    // server-rendered HTML here for the framework's default form-field
    // wiring to apply to.
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "mm.csrf";
    // Spelled out rather than left to the framework defaults (which already
    // match these values) so a future reader doesn't have to know them by
    // heart, matching the style of every other cookie in this file.
    options.Cookie.HttpOnly = true;
    // Strict, not Lax: this cookie is only ever read back by a same-origin
    // fetch the SPA itself makes - unlike the OIDC correlation/nonce cookies
    // above, nothing here needs to survive a cross-site top-level redirect.
    options.Cookie.SameSite = SameSiteMode.Strict;
    // Dev-only (NFR-SEC-05): same plain-HTTP tradeoff as the session cookie.
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

// ADR-0014: CSRF protection lives here, once, rather than in every
// downstream service - only state-changing calls to the proxied API need
// it (CsrfProtection.RequiresValidation excludes GET/HEAD/OPTIONS and
// everything outside /api/v1, including /bff/login|logout, which are GET
// browser navigations, not fetch calls).
app.Use(async (context, next) =>
{
    if (CsrfProtection.RequiresValidation(context.Request.Method, context.Request.Path))
    {
        var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
        if (!await antiforgery.IsRequestValidAsync(context))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.4",
                Title = "CSRF token missing or invalid",
                Status = StatusCodes.Status403Forbidden,
                Detail = "The X-CSRF-TOKEN header is missing or does not match the mm.csrf cookie. Call GET /bff/csrf to obtain a fresh pair.",
                Extensions =
                {
                    ["code"] = "gateway.csrf.invalid",
                    ["traceId"] = context.TraceIdentifier,
                },
            });
            return;
        }
    }

    await next(context);
});

// No business logic here (ADR-0004): routing only. Everything under /api/v1
// goes through this proxy to the service configured in the
// ReverseProxy:Clusters section. NFR-ARC-02 also needs Catalog's own port to
// stay unpublished, which deploy/compose/docker-compose.yml already does
// (catalog-api has no `ports:` entry, only gateway/web do) - the remaining
// gap is Kubernetes network policy (phase 5+), not Compose.
app.MapGet("/health/live", () => Results.Ok());
app.MapGet("/health/ready", () => Results.Ok());

app.MapAuthEndpoints();
app.MapReverseProxy();

app.Run();

public partial class Program;
