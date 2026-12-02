# MicroMart

[![CI - .NET](https://github.com/IgorLeshin/MicroMart/actions/workflows/ci-dotnet.yml/badge.svg)](https://github.com/IgorLeshin/MicroMart/actions/workflows/ci-dotnet.yml)
[![CI - web](https://github.com/IgorLeshin/MicroMart/actions/workflows/ci-web.yml/badge.svg)](https://github.com/IgorLeshin/MicroMart/actions/workflows/ci-web.yml)
[![CI - E2E smoke](https://github.com/IgorLeshin/MicroMart/actions/workflows/ci-e2e.yml/badge.svg)](https://github.com/IgorLeshin/MicroMart/actions/workflows/ci-e2e.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

A learning e-commerce system built from microservices with .NET, React, PostgreSQL, Redis, Kafka and Keycloak. It runs in Docker Compose and in a local Kubernetes cluster.

The goal is to learn a production-like architecture in practice, one or two technologies at a time: a database per service, a cache, a message broker, a BFF with OpenID Connect, distributed tracing, Kubernetes, and an order saga built twice — first as choreography, then as orchestration. The work is **document-driven**: every change starts as a requirement, a contract or an architecture decision record (ADR), and only then becomes code.

## Architecture

```mermaid
flowchart LR
    Browser[Browser: React SPA] --> Web[web: nginx]
    Browser -->|OIDC sign-in| KC[Keycloak]
    Web --> GW[Gateway: YARP + BFF]
    GW --> CAT[Catalog]
    GW --> BSK[Basket]
    GW --> ORD[Order + saga orchestrator]
    GW --> INV[Inventory]
    GW --> PAY[Payment]
    BSK -->|prices| CAT
    ORD -->|prices| CAT
    ORD -->|read basket| BSK
    BSK -.->|cache| RDS[(Redis)]
    ORD <-->|commands / replies| K{{Kafka}}
    INV <-->|commands / replies| K
    PAY <-->|commands / replies| K
```

Each service owns its PostgreSQL database; no service reads another service's database. All services and the gateway send traces, metrics and logs over OTLP to Aspire Dashboard. In Kubernetes, Envoy Gateway (Gateway API) is the cluster entry point.

More detail: the [architecture overview](docs/03-architecture-overview.md) (C4 diagrams, service boundaries, cross-cutting concerns) and two interactive pages — [the architecture by phase](docs/architecture/index.html) and [where the tokens are during sign-in](docs/architecture/token-boundary.html) (download a page and open it in a browser).

## What is worth a look

| Topic | Where |
|-------|-------|
| **The order saga, built twice.** Choreography first (the tag `saga-choreography`), then rewritten as orchestration inside Order: commands over Kafka, confirmed compensations, a deadline, the saga state in an admin API. A written comparison of the two approaches. | [docs/07-order-saga.md](docs/07-order-saga.md), [ADR-0022](docs/adr/0022-saga-orchestration-approach.md) |
| **Reliable messaging.** Transactional outbox, idempotent consumers, a retry limit and a dead-letter topic, W3C trace context carried in Kafka headers. | [src/BuildingBlocks](src/BuildingBlocks), [docs/06](docs/06-api-and-event-conventions.md) |
| **Tokens never reach JavaScript.** The gateway is a BFF: the OIDC code flow with Keycloak, an httpOnly session cookie, CSRF protection. Services validate the JWT themselves (defense in depth); service-to-service calls use Client Credentials. | [ADR-0014](docs/adr/0014-spa-auth-bff-and-service-auth.md), [token boundary page](docs/architecture/token-boundary.html) |
| **Idempotent checkout.** The `Idempotency-Key` is stored with the order in one transaction and scoped to the user; a unique constraint, not a pre-check, decides the race. | [FR-ORD-04](docs/01-requirements.md) |
| **Resilience.** Polly timeouts, retries and circuit breakers. A Catalog outage does not take Basket or Order down; a Redis outage falls back to PostgreSQL. | [docs/04](docs/04-engineering-handbook.md) |
| **Kubernetes locally.** Kustomize base and overlays, Gateway API, probes, HPA, zero-downtime rolling updates checked under k6 load, and a measured resource footprint for each component. | [deploy/k8s](deploy/k8s), [resource footprint](docs/runbooks/resource-footprint.md) |
| **Contract-first.** OpenAPI for every service, AsyncAPI and JSON Schema for events, contract tests in CI. | [docs/api](docs/api) |
| **Decisions on record.** 24 ADRs, from the monorepo layout to the saga engine. | [docs/adr](docs/adr) |

## Tech stack

| Area | Technology |
|------|------------|
| Services | .NET 10, ASP.NET Core Minimal APIs, EF Core, FluentValidation; Domain / Application / Infrastructure / Api layers checked by architecture tests |
| Front end | React 19, TypeScript, Vite, React Router, TanStack Query, API types generated from the OpenAPI contracts (openapi-typescript) |
| Data | PostgreSQL (one database per service), Redis (cache-aside) |
| Messaging | Kafka (KRaft), Confluent.Kafka with a thin in-house wrapper |
| Identity | Keycloak (realm as code), OpenID Connect, YARP gateway as a BFF |
| Observability | OpenTelemetry (traces, metrics, logs), Aspire Dashboard |
| Deployment | Docker Compose; Kubernetes (Docker Desktop) with Kustomize and Envoy Gateway; Azure (AKS, Bicep) is planned |
| Testing | xUnit, Testcontainers, Vitest, React Testing Library, Playwright, k6 |
| CI | GitHub Actions: .NET build and tests with an 80% coverage gate, web lint, format and tests, E2E against Docker Compose, CodeQL |

## Run it locally

Requirements: Docker Desktop.

```bash
docker compose -f deploy/compose/docker-compose.yml up --build -d
```

| What | Address |
|------|---------|
| Shop (SPA) | http://localhost:3000 |
| Keycloak | http://localhost:8081 |
| Telemetry (Aspire Dashboard) | http://localhost:18888 |

Demo users (local only): `customer1` / `customer1-dev-only` and `admin1` / `admin1-dev-only`. A customer fills a basket, places an order and can cancel it. An admin manages products and stock, sees the saga of every order and can switch the fake payment provider into failure modes. The scenarios to try by hand, with the traces to look for, are in the [manual walkthrough](docs/runbooks/manual-walkthrough.md).

To run on a local Kubernetes cluster instead: `deploy/k8s/install-cluster-infra.sh` once, then `deploy/k8s/deploy-local.sh`. Developer setup (SDKs, tests): [dev-setup](docs/runbooks/dev-setup.md).

All passwords and client secrets in this repository are local development values named `*-dev-only`; see [SECURITY.md](SECURITY.md).

## Tests

```bash
dotnet test MicroMart.slnx     # about 760 tests in 29 projects, Testcontainers needs Docker
cd web && npm ci && npm test   # unit and component tests
npm run test:e2e               # in web/: Playwright, needs the Compose stack running
```

## How it was built

The project follows a [roadmap](docs/02-roadmap.md) of small phases, each with exit criteria. The [document map](docs/README.md) lists every document. The process for each change: requirement (`FR-*` / `NFR-*`) → ADR → contract → failing test → code → review. The requirement ID goes into test names and commit messages.

The code was written with [Claude Code](https://claude.com/claude-code) as an AI pair programmer: the assistant writes code from the documents; the owner reviews every step, makes the decisions and accepts the ADRs. [CLAUDE.md](CLAUDE.md) holds the working rules the assistant follows.

## Status

| Phase | Topic | State |
|-------|-------|-------|
| 0–1 | Documentation; walking skeleton (.NET, PostgreSQL, YARP, React, Compose, CI) | done |
| 2 | Security and basket (Keycloak, BFF, Redis) | done |
| 3 | Orders and events (Kafka, outbox, idempotency) | done |
| 4 | Observability and resilience (OpenTelemetry, Polly) | done |
| 5 | Kubernetes locally (Kustomize, Gateway API, HPA, k6) | done |
| 6 | Saga (choreography → orchestration) | done |
| 6.1 | UI to check every saga scenario by hand | done |
| 7 | Azure (AKS, Bicep) at minimal cost | planned |
| 8 | Polyglot storage (MongoDB, Elasticsearch, notifications) | planned |

## License

[MIT](LICENSE)
