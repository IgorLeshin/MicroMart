# 03. Architecture Overview

Status: Draft · Updated: 2026-11-30

The target architecture. It is built step by step following the [roadmap](02-roadmap.md); in each phase only part of it exists. A visual version with a phase switch: the artifact "MicroMart architecture" (https://claude.ai/artifact/1CQBbiQ9hLz1UrzXaLgK7Z) and its English copy in the repository, [architecture/index.html](architecture/index.html) (open it in a browser; saved on 2026-11-30). The source of truth is this document.

## C4 Level 1 — context

```mermaid
flowchart LR
    Guest[Guest / Customer] -->|HTTPS| MM[MicroMart]
    Admin[Administrator] -->|HTTPS| MM
    MM -->|SMTP sandbox| Mail[MailHog]
    MM -.->|stub| PSP[Fake Payment Provider]
```

## C4 Level 2 — containers

```mermaid
flowchart TB
    SPA[React SPA] -->|cookie session| GW[API Gateway YARP + BFF]
    GW -->|OIDC Authorization Code| KC[Keycloak]
    GW -.->|JWKS| KC
    GW --> CAT[Catalog Service]
    GW --> BSK[Basket Service]
    GW --> ORD[Order Service]
    BSK -->|prices| CAT
    ORD -->|prices at checkout| CAT
    CAT --> PGC[(PostgreSQL catalog)]
    BSK --> PGB[(PostgreSQL basket)]
    BSK -.->|read cache| RDS[(Redis)]
    ORD --> PGO[(PostgreSQL orders)]
    INV[Inventory Service] --> PGI[(PostgreSQL inventory)]
    PAY[Payment Service] --> PGP[(PostgreSQL payment)]
    NTF[Notification Service] --> PGN[(PostgreSQL notification)]
    ORD <-->|events| K{{Kafka}}
    INV <-->|events| K
    PAY <-->|events| K
    NTF -->|events| K
    KC --> PGK[(PostgreSQL keycloak)]
```

## Services and boundaries

| Service | Responsibility | Storage | Owns data | Phase |
|---------|----------------|---------|-----------|-------|
| Gateway | Routing, BFF (sign-in, sessions), JWT validation, rate limiting | — (sessions in memory or Redis) | — | 1 |
| Catalog | Products, categories, batch price lookup | PostgreSQL | Product, Category | 1 |
| Basket | The customer's basket (long-lived, across devices) | PostgreSQL + Redis (read cache) | Basket, BasketItem | 2 |
| Order | Orders and their statuses, the price snapshot | PostgreSQL | Order, OrderItem | 3 |
| Inventory | Stock and reservations | PostgreSQL | StockItem, Reservation | 3 |
| Payment | Payment (stub), refunds | PostgreSQL | Payment | 6 |
| Notification | Notifications | PostgreSQL, maybe MongoDB later | Notification | 8 |
| Keycloak | Users, roles, tokens | PostgreSQL | User | 2 |

The starting set (phases 1–3): Gateway, Catalog, Basket, Order, Inventory — that is, 4–5 services of our own. Payment and Notification are added later.

## Communication

- **Synchronous (REST/JSON):** client ↔ gateway ↔ services; Basket and Order ask Catalog for prices (ADR-0013). Contracts: OpenAPI.
- **Asynchronous (Kafka):** domain events between services. Contracts: event schemas (AsyncAPI, JSON Schema). At-least-once delivery, idempotent consumers, publishing through the outbox.
- **Rule:** a service does not read another service's database, only its API or events. Between services we store references by ID and snapshots, but not copies of entities.
- **The order saga (phase 6):** Order, Inventory and Payment agree on an order through events (first choreography, then orchestration) — [07-order-saga.md](07-order-saga.md).
- Contract conventions: [06-api-and-event-conventions.md](06-api-and-event-conventions.md).

## Cross-cutting concerns

| Concern | Approach | Phase |
|---------|----------|-------|
| Authentication | Keycloak, OIDC; the Gateway as a BFF for the SPA, JWT in the services (ADR-0014) | 2 |
| Observability | OpenTelemetry (OTLP) everywhere | 4 |
| Configuration | Environment variables, secrets outside git | 1 |
| Database migrations | EF Core migrations, applied at startup or by a separate job | 1 |
| Resilience | Polly | 4 |
| Deployment | Compose → Kubernetes → AKS (Bicep) | 1 / 5 / 7 |

## Structure of each service (preliminary)

Layers: `Api` (endpoints, DTOs) → `Application` (use cases) → `Domain` → `Infrastructure` (EF Core, Kafka, Redis). For simple services one project with folders is allowed. The decision is refined by an ADR at the start of phase 1.

## Open decisions

The questions are written as ADRs with the Proposed status; the list and the deadlines are in [02-roadmap.md](02-roadmap.md#decisions-to-make-before-a-phase-starts).

| Question | Where |
|----------|-------|
| The Azure budget and a Visual Studio subscription | [05-cost-policy.md](05-cost-policy.md#open-questions-to-close-before-phase-7) |
| How to build the saga orchestration | ADR-0022, created in phase 6 before the orchestration step |

ADR-0009 (CI/CD), ADR-0015 (Compose), ADR-0014 (SPA sign-in), ADR-0007 (Kafka as the broker), ADR-0016 (the Kafka client library), ADR-0019 (the local telemetry backend), ADR-0020 (Kustomize) and ADR-0021 (Gateway API) are accepted and are no longer listed here — see their `Accepted` status in the files themselves.
