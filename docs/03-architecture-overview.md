# 03. Architecture Overview

Status: Draft · Updated: 2026-12-02

The target architecture. It is built step by step following the [roadmap](02-roadmap.md); in each phase only part of it exists. Phases 1–6.1 are built; phases 7 (Azure) and 8 (Notification, MongoDB, Elasticsearch) are planned. A visual version with a phase switch: the artifact "MicroMart architecture" (https://claude.ai/artifact/1CQBbiQ9hLz1UrzXaLgK7Z) and its English copy in the repository, [architecture/index.html](architecture/index.html) (open it in a browser; updated on 2026-11-30). The source of truth is this document.

## C4 Level 1 — context

```mermaid
flowchart LR
    Guest[Guest / Customer] -->|HTTP locally, HTTPS in Azure| MM[MicroMart]
    Admin[Administrator] -->|HTTP locally, HTTPS in Azure| MM
    MM -.->|SMTP sandbox, phase 8| Mail[MailHog]
```

The payment provider is not an external system: it is a fake provider inside the Payment service (FR-PAY-01).

## C4 Level 2 — containers

```mermaid
flowchart TB
    BR[Browser: React SPA] -->|SPA files, API, sign-in| WEB[web: nginx]
    BR -->|OIDC redirect| KC[Keycloak]
    WEB -->|/api/v1, /bff, OIDC callbacks| GW[API Gateway YARP + BFF]
    GW -->|tokens, JWKS| KC
    GW --> CAT[Catalog Service]
    GW --> BSK[Basket Service]
    GW --> ORD[Order Service]
    GW --> INV[Inventory Service]
    GW --> PAY[Payment Service]
    BSK -->|prices| CAT
    ORD -->|prices at checkout| CAT
    ORD -->|read and empty the basket| BSK
    CAT --> PGC[(PostgreSQL catalog)]
    BSK --> PGB[(PostgreSQL basket)]
    BSK -.->|cache| RDS[(Redis)]
    ORD --> PGO[(PostgreSQL orders)]
    INV --> PGI[(PostgreSQL inventory)]
    PAY --> PGP[(PostgreSQL payment)]
    ORD <-->|commands / replies| K{{Kafka}}
    INV <-->|commands / replies| K
    PAY <-->|commands / replies| K
    K -.->|events, phase 8| NTF[Notification Service, phase 8]
    NTF -.-> PGN[(PostgreSQL notification, phase 8)]
    KC --> PGK[(PostgreSQL keycloak)]
```

Not drawn: every service also reads the Keycloak signing keys (JWKS); Basket and Order get their own Client Credentials tokens from Keycloak for the calls to Catalog; the Gateway and the services send telemetry to Aspire Dashboard (ADR-0019). In Kubernetes, Envoy Gateway (Gateway API, ADR-0021) is the entry point in front of `web` and Keycloak.

## Services and boundaries

| Service | Responsibility | Storage | Owns data | Phase |
|---------|----------------|---------|-----------|-------|
| Gateway | Routing, BFF (sign-in, sessions, token refresh), CSRF protection, rate limiting | — (sessions in memory or Redis; today in memory, Redis is in the backlog) | — | 1 |
| Catalog | Products, categories, batch price lookup | PostgreSQL | Product, Category | 1 |
| Basket | The customer's basket (long-lived, across devices) | PostgreSQL + Redis (cache) | CustomerBasket, BasketItem | 2 |
| Order | Orders and their statuses, the price snapshot, the saga orchestrator (ADR-0022) | PostgreSQL | CustomerOrder, OrderItem, OrderSaga | 3 (the saga 6) |
| Inventory | Stock and reservations | PostgreSQL | Stock, Reservation | 3 (reservations 6) |
| Payment | Payment (a fake provider), refunds | PostgreSQL | OrderPayment | 6 |
| Notification | Notifications | PostgreSQL or MongoDB, decided in phase 8 | Notification | 8 (planned) |
| Keycloak | Users, roles, tokens | PostgreSQL | User | 2 |

Our own services today: Gateway, Catalog, Basket, Order, Inventory and Payment. Notification is added in phase 8.

## Communication

- **Synchronous (REST/JSON):** browser → `web` (nginx) → Gateway → services. Basket and Order ask Catalog for prices (ADR-0013); Order reads the basket at checkout and empties it after the order is saved. Contracts: OpenAPI.
- **Asynchronous (Kafka):** commands and events between Order, Inventory and Payment. Contracts: AsyncAPI, JSON Schema. At-least-once delivery, idempotent consumers, publishing through the outbox, a DLQ after 5 failed attempts.
- **Rule:** a service does not read another service's database, only its API or messages. Between services we store references by ID and snapshots, but not copies of entities.
- **The order saga (phase 6):** orchestration. A module inside Order sends commands to Inventory and Payment through Kafka and waits for their replies; every compensation is confirmed (ADR-0022). The first version was choreography; it is kept in the tag `saga-choreography`. Design and comparison: [07-order-saga.md](07-order-saga.md).
- **The basket cache:** reads are cache-aside; a change is committed in PostgreSQL and then written to Redis with a TTL of 10 minutes. An unavailable Redis does not break the basket (NFR-REL-03).
- Contract conventions: [06-api-and-event-conventions.md](06-api-and-event-conventions.md).

## Cross-cutting concerns

| Concern | Approach | Phase |
|---------|----------|-------|
| Authentication | Keycloak, OIDC; the Gateway as a BFF for the SPA. The Gateway adds the access token to proxied requests, and each service validates the JWT itself (ADR-0014). The sign-in step by step, and where the tokens are at each step: the artifact "Token Boundary" (https://claude.ai/artifact/7CBMaJ6u6FvEFJAKu6uvoS) and its English copy in the repository, [architecture/token-boundary.html](architecture/token-boundary.html) (open it in a browser; checked against the code on 2026-12-02) | 2 |
| Observability | OpenTelemetry (OTLP) in the Gateway and the services; locally Aspire Dashboard (ADR-0019) | 4 |
| Configuration | Environment variables, secrets outside git | 1 |
| Database migrations | EF Core migrations, applied by a separate job (a one-off container in Compose, a `Job` in Kubernetes); at startup only with `dotnet run` in Development | 1 |
| Resilience | Polly on HTTP calls between services and to the payment provider; retries and a DLQ in Kafka consumers | 4 |
| Deployment | Compose → Kubernetes (Kustomize, ADR-0020) → AKS (Bicep, planned) | 1 / 5 / 7 |

## Structure of each service

Layers (ADR-0017): `X.Domain` ← `X.Application` ← `X.Infrastructure` (EF Core, Kafka, Redis); `X.Api` (endpoints, DTOs) is the composition root. Architecture tests check the dependency rule. All five services with a domain (Catalog, Basket, Order, Inventory, Payment) use these four projects; the Gateway is one project. Shared code is in `src/BuildingBlocks`: `Messaging` (outbox, consumer, DLQ), `Observability`, `Resilience`.

## Open decisions

All ADRs are accepted; no ADR has the Proposed status. Decisions by phase are in [02-roadmap.md](02-roadmap.md#decisions-to-make-before-a-phase-starts). Still open:

| Question | Where |
|----------|-------|
| The Azure budget and a Visual Studio subscription (blocks phase 7) | [05-cost-policy.md](05-cost-policy.md#open-questions-to-close-before-phase-7) |
| The stores of phase 8 (MongoDB, Elasticsearch, the Notification database) | An ADR in phase 8 |
