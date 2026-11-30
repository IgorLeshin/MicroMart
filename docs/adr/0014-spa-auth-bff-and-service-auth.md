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
