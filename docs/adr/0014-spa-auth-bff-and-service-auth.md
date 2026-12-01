# ADR-0014: SPA authentication (Gateway as a BFF) and calls between services

- Status: Accepted (2026-09-23)
- Date: 2026-09-21
- Related: ADR-0004, ADR-0005, FR-IDN-01…03, NFR-SEC-01, NFR-SEC-04
- Translated to English: 2026-11-29 (ADR-0023)

## Context

The React SPA must sign in through Keycloak. Tokens that JavaScript in the browser can reach are vulnerable to XSS. Also, the system may get other clients (a mobile app), and services need to call each other.

## Options for the SPA

1. **Tokens in the browser** (a public client, Authorization Code + PKCE, the token in memory or in browser storage). Simple, the classic SPA approach; risk of the token being stolen through XSS.
2. **BFF:** a server-side part (our Gateway on YARP) runs OIDC as a confidential client, keeps the tokens on the server and gives the browser only an httpOnly session cookie. JavaScript cannot reach the tokens. More work (sessions, CSRF), but it matches the current recommendations for browser applications.

## Options for calls between services

A. Forward the user's JWT. B. Client Credentials (service accounts in Keycloak). C. The network inside the cluster is trusted, no tokens (only at the start).

## Decision

- **SPA: a BFF in the Gateway.** A cookie (httpOnly, Secure, SameSite=Lax/Strict) + CSRF protection (a header and a check). The Gateway adds `Authorization: Bearer` when proxying to services. Non-browser clients (a future mobile app) call the Gateway with a bearer token directly.
- **Between services:** for actions on behalf of a user (Order, Basket) the user's JWT is forwarded; for internal calls without a user (for example, reading the public catalog) Client Credentials are used. Services validate the token themselves (defense in depth) and do not trust only the Gateway.

## Consequences

Phase 2 becomes more complex: sessions, CSRF, configuration of Keycloak clients (confidential for the BFF). In return you learn a modern scheme that is in real demand, not the outdated "token in localStorage". If it turns out too heavy, a rollback to option 1 is recorded in a new ADR.

**Clarification (2026-09-23, after a `security-reviewer` finding in the review of Catalog JWT validation):** `ValidateAudience = false` in the services is not a weakening, but a consequence of the fact that the access token of the `micromart` realm does not carry an `aud` claim yet (there is no audience mapper on the client). A side effect: nothing checks `azp` (which client requested the token), so today a user's `admin` role works for any client of this realm, not only for `gateway-bff`. This is not exploitable now — `gateway-bff` is the only client, and the services cannot be reached directly (NFR-ARC-02). Revisit when a second client appears (a mobile app, a service account): add an audience mapper and `ValidateAudience = true`.

**Clarification (2026-12-01, the documentation checked against the code):**

- **Direct bearer calls from non-browser clients are not implemented.** Today the Gateway accepts only the cookie session: it removes the client's `Authorization` header and then adds the token from the session, if there is one. This is deliberate and covered by a test (`BearerTokenForwardingTests`). A changing request under `/api/v1` also needs the CSRF pair, whatever the client is. The sentence in the decision stays as a possible extension; mobile clients are out of scope now ([00-vision.md](../00-vision.md)).
- **When to implement it:** when a real non-browser client appears. Before that: a requirement; a separate Keycloak client (public, Authorization Code + PKCE); a JWT bearer scheme in the Gateway next to the cookie; a CSRF exemption only for requests authenticated by a bearer token, with a defined result when a request carries both a cookie and a token; audience validation in all services. The item is in the [backlog](../02-roadmap.md#backlog).
- **`gateway-bff` is no longer the only client.** `basket-service` and `order-service` (Client Credentials) were added in phase 3, so the condition "revisit when a second client appears" from the clarification above is met. The risk is still limited: these service accounts do not have the `admin` role, and the services cannot be reached directly (NFR-ARC-02). The audience mapper and `ValidateAudience = true` are in the backlog (PR-0082), to be done before phase 7.
