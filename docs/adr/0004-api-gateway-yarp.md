# ADR-0004: API Gateway on YARP (with the BFF sign-in functions in it)

- Status: Accepted (2026-09-21)
- Date: 2026-09-21
- Related: NFR-ARC-02, NFR-SEC-01, NFR-SEC-03
- Translated to English: 2026-11-29 (ADR-0023)

## Context

The SPA must not know about internal services. Token validation, rate limiting and routing are best done in one place.

## Options

1. YARP (.NET reverse proxy): C# code, flexible configuration, the same stack, easy to test.
2. Ocelot: simpler, but less actively developed.
3. An off-the-shelf gateway (Kong, Envoy, NGINX Ingress): powerful, but outside the .NET stack; some of its functions will move to the Kubernetes ingress in phase 5.
4. A separate BFF for React: useful when screens need data aggregated from several services.

## Decision (proposal)

YARP as the gateway (routing, JWT, rate limiting). **The BFF functions for sign-in and sessions (cookie, tokens kept on the server) live in the same Gateway**, because this is a question of SPA security, not only of aggregation: see [ADR-0014](0014-spa-auth-bff-and-service-auth.md). Data aggregation for complex screens (for example, "my orders") will be added to the Gateway or moved to a separate service when it is needed.

## Consequences

One entry point and one place for cross-cutting policies. The Gateway becomes a critical component: it needs health checks and must have no business logic. In phase 5 the Kubernetes ingress controller will stand in front of the gateway as the external load balancer.
