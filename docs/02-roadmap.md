# 02. Roadmap

Status: Draft · Updated: 2026-12-02

Estimates in "days" are working days of ~4 hours. The estimates are rough and the deadlines are not critical; in total about 56–76 working days (3–4 calendar months) without a buffer. A phase is closed only when its **exit criteria** are met and the documents are in sync with the code.

Rule: one or two new technologies per phase. The order of the phases can be changed only by changing this document.

## Overview

| Phase | Topic | New | Days | Azure |
|-------|-------|-----|------|-------|
| 0 | Documentation and preparation | ADRs, repository, hooks | 2–3 | no |
| 1 | Walking skeleton | .NET, PostgreSQL, Docker Compose, YARP, React, CI | 8–10 | no |
| 2 | Security and basket | Keycloak, BFF, JWT, Redis cache | 6–8 | no |
| 3 | Orders and events | Kafka, outbox, idempotency, Testcontainers | 8–10 | no |
| 4 | Observability and resilience | OpenTelemetry, Polly, health checks | 5–7 | no |
| 5 | Kubernetes locally | kind/Docker Desktop, ingress, Helm or Kustomize, resource measurement | 8–10 | no |
| 6 | Saga | Warehouse, payment stub, choreography → orchestration | 8–12 | no |
| 6.1 | UI for manual checking | — (no new technologies: basket, orders, order admin, dev tools in the SPA) | 4–6 | no |
| 7 | Azure | Bicep, AKS, OTel backend | 5–8 | **yes** |
| 8 | Polyglot storage | MongoDB, Elasticsearch, notifications | 6–8 | no (local) |

## Decisions to make before a phase starts

| Before phase | Decision | Document | Recommendation |
|--------------|----------|----------|----------------|
| 1 | Local orchestration | [ADR-0015](adr/0015-local-orchestration-compose.md) | Docker Compose — **accepted** |
| 1 | CI/CD platform | [ADR-0009](adr/0009-ci-cd-platform.md) | GitHub Actions + GHCR — **accepted** |
| 1 | Contracts before code | [ADR-0012](adr/0012-contract-first.md) | contract-first — **accepted** |
| 1 | Data between services | [ADR-0013](adr/0013-cross-service-data.md) | ID references + a snapshot at checkout — **accepted** |
| 1 | Gateway | [ADR-0004](adr/0004-api-gateway-yarp.md) | YARP — **accepted** |
| 1 | Service structure and the .NET stack | [ADR-0017](adr/0017-service-structure-and-dotnet-stack.md) | minimal API, layers, EF Core, no MediatR/AutoMapper — **accepted** |
| 1 | Frontend stack | [ADR-0018](adr/0018-frontend-stack.md) | Vite + React + TS, TanStack Query, a client from OpenAPI — **accepted** |
| 2 | SPA sign-in and calls between services | [ADR-0014](adr/0014-spa-auth-bff-and-service-auth.md) | BFF in the Gateway — **accepted** |
| 3 | Message broker | [ADR-0007](adr/0007-message-broker-kafka.md) | Kafka (KRaft, one broker) — **accepted** |
| 3 | Kafka library | [ADR-0016](adr/0016-kafka-client-library.md) | Confluent.Kafka + a thin wrapper — **accepted** |
| 4 | Local telemetry backend | [ADR-0019](adr/0019-local-telemetry-backend.md) | Aspire Dashboard — **accepted** |
| 5 | Helm or Kustomize | [ADR-0020](adr/0020-k8s-manifest-tooling.md) | Kustomize — **accepted** |
| 5 | Cluster entry point | [ADR-0021](adr/0021-cluster-entry-gateway-api.md) | Gateway API + Envoy Gateway (ingress-nginx is EOL since 03.2026) — **accepted** |
| 6 (before the orchestration step) | How to build the saga orchestration: our own state machine or Wolverine; commands over HTTP or Kafka | [ADR-0022](adr/0022-saga-orchestration-approach.md) — our own state machine in Order, commands through Kafka, replacing the choreography — **accepted** | does not block the start of phase 6 — the choreography is built on the accepted ADR-0010/0016 |
| 7 | Azure budget (a number) | [05-cost-policy.md](05-cost-policy.md) | **blocks phase 7** |

A phase does not start while its decisions are in the Proposed status.

## Phase 0. Documentation and preparation

**Goal:** record the requirements, the architecture and the decisions before the code.
**Content:** documents 00–06, the glossary, ADRs 0001–0016, CLAUDE.md, `git init`, `.gitattributes`, `.editorconfig`, the prompt journal with hooks (`docs/prompts/`, `.claude/hooks/`; the journal is local only since 2026-12-02, ADR-0024).
**Exit:** the project owner has accepted the documents; the ADRs marked "before phase 1" are accepted; the first commit is made.

## Phase 1. Walking skeleton

**Goal:** a thin end-to-end slice that runs and is tested: React → Gateway → Catalog → PostgreSQL.
**Content:** the solution structure (`global.json`, `Directory.Build.props`, `Directory.Packages.props`), the Catalog service with EF Core migrations and seed data, the YARP gateway, a React catalog page, `docker-compose.yml`, CI (build + test), the catalog OpenAPI contract in `docs/api/`, a smoke E2E (Playwright: the catalog opens).
**Requirements:** FR-CAT-01/02/05, FR-WEB-01 (part), NFR-ARC-01/02, NFR-OPS-01…04, NFR-SEC-02, NFR-TST-01/02.
**Exit:** `docker compose up` brings everything up; the catalog with seed data is shown in the browser; CI is green; coverage ≥ 80%.

## Phase 2. Security and basket

**Goal:** authentication and a second service with long-lived data and a cache.
**Content:** Keycloak (the realm as code, dev credentials marked explicitly), the Gateway as a BFF (ADR-0014), JWT validation in the services, roles, the catalog admin CRUD, the Basket service on PostgreSQL with Redis as a read cache (cache-aside), rate limiting, E2E: sign-in and basket.
**Requirements:** FR-CAT-03, FR-BSK-01/02, FR-IDN-01…03, FR-WEB-02/03, NFR-SEC-01/03/04/05.
**Exit:** a customer signs in and keeps a basket from any client; another user's basket cannot be read (a test); the admin endpoints are closed; the tokens cannot be reached by JavaScript.

## Phase 3. Orders and events

**Goal:** the first asynchronous communication.
**Content:** the Order service, Kafka in compose, the transactional outbox, idempotent consumers, the Inventory service, the batch price request in Catalog, event schemas and AsyncAPI, contract tests, Testcontainers, a checkout E2E.
**The phase scenario:** checkout creates an order (`Created`) and the event `order.created`; Inventory decreases the stock when it receives it (simplified, without reservations); a repeated delivery of the event does not decrease the stock a second time.
**Requirements:** FR-ORD-01…04, FR-INV-01/04, FR-CAT-06, FR-BSK-03/04/05, NFR-ARC-03/04.
**Exit:** an order is created; a duplicate event does not change the stock; losing the broker does not lose events (a test); the event contracts are checked in CI.

## Phase 4. Observability and resilience

**Goal:** see the system from the inside and survive failures.
**Content:** OpenTelemetry (traces, metrics, logs), a local backend (Aspire Dashboard as a container, ADR), Polly (timeout, retry, circuit breaker), health checks, a limit on the number of attempts and a DLQ for Kafka consumers + DLQ monitoring (before this phase the consumers retry a message with no limit on attempts and without a DLQ, see [docs/06](06-api-and-event-conventions.md#delivery-and-consumers)), chaos exercises (stopping a service).
**Requirements:** NFR-OBS-01/02, NFR-REL-01/02, NFR-SEC-06.
**Exit:** OpenTelemetry traces go through HTTP and Kafka without breaks — NFR-OBS-02 literally, not "one trace from the browser... to the consumer" (a stronger early wording of the goal: the outbox relay runs on a separate background timer outside the context of the original HTTP request, so the trace `<topic> publish`→`<topic> process` is not a continuation of the browser checkout request but its own trace from the moment of publishing; clarified at the phase close, live check PR-0062); stopping Catalog does not bring Basket down (live check PR-0063, including the write path — Order answers `503` instead of creating an order on incomplete data).

## Phase 5. Kubernetes locally

**Goal:** orchestration without costs and **measuring resources** for the future phase 7.
**Content:** manifests (Helm or Kustomize — an ADR), an ingress controller as the load balancer (Gateway API + Envoy Gateway, ADR-0021), ConfigMap/Secret, probes, HPA, rolling update, a load test (k6), **measuring the actual requests/limits and the memory use of each component** (the result in `docs/runbooks/resource-footprint.md`).
**Requirements:** NFR-PERF-01.
**Exit:** the system works in the local cluster; rolling update without downtime; HPA scales under load; the resource table is ready. Done (checked at the phase close, PR-0077): all components in Docker Desktop Kubernetes, the full E2E suite (9/9, including checkout through Kafka and the stock decrease) green against `micromart.local` (PR-0071, PR-0077); `web`/`gateway`/4 APIs — 3372 requests during a rolling update without a single non-`200` (PR-0074); HPA `catalog-api` 1→2→3 under k6 100 RPS with p95 4.6 ms (PR-0075/PR-0076); the table is [resource-footprint.md](runbooks/resource-footprint.md). Caveats: `order-api` and `gateway` without HPA (backlog), the traffic is spread across replicas only on average over time (PR-0076).

## Phase 6. Saga

**Goal:** consistency of an order between Order, Inventory and Payment.
**Content:** Payment (a fake provider with failures), warehouse reservations, the `Confirmed`/`Paid`/`Completed` statuses, the saga as **choreography** (events + compensations), then rewriting it as **orchestration** (the approach is [ADR-0022](adr/0022-saga-orchestration-approach.md)) and a written comparison.
**The saga design:** [07-order-saga.md](07-order-saga.md) — the event flow, the state machines, compensations, timeouts, races.
**Requirements:** FR-ORD-02/05/06/07, FR-INV-02/03, FR-PAY-01/02.
**Exit:** the success, payment decline, not-enough-stock and timeout scenarios end in a consistent state; a document comparing choreography and orchestration. Done (checked at the phase close, PR-0089): both implementations passed the same E2E `saga.spec.ts` on the cluster — the choreography (the `saga-choreography` tag, PR-0084) and the orchestration (PR-0088, 14/14, the saga outcome is checked through `GET /orders/{id}/saga`); the provider timeout is in the E2E, the saga deadline is checked by the Order integration tests and live (PR-0082/0083, and in PR-0088 it cancelled by itself two orders stuck before the fix, and their compensations stayed visible as stuck); the comparison is [07-order-saga.md](07-order-saga.md#comparing-choreography-and-orchestration). Caveats are in the backlog and in the phase 7 prerequisites (Kafka authentication and tying a reply to the command id, creating topics at deployment).

## Phase 6.1. UI for manual checking

**Goal:** walk through all saga scenarios by hand in the browser and look at their telemetry — for learning. Closes the FR-WEB-01 debt (the basket, checkout and orders in phases 2–3 were checked only through the API).
**Design:** [08-ui-for-manual-testing.md](08-ui-for-manual-testing.md) — the pages, the DDD rules for the UI, status polling, the contract change, the manual check scenarios.
**Content:** in the SPA — "Add to basket", the basket, checkout with `Idempotency-Key`, my orders and the order page with cancellation; the order admin (the list of all orders, a page with the saga, the reservation and the payment, completion); the stock in the product admin; a "Dev tools" page with the fake provider switch. In Order — the admin order list with a filter by status; in Inventory — the batch stock read `listStock` (added during the phase review, PR-0098: one read per row of the product admin used up the Gateway limit). The domain and the saga do not change: payment stays an automatic saga step, there is no "Pay" button (the owner's decision, 2026-10-03).
**Requirements:** FR-WEB-01 (completion), FR-WEB-04/05/06, FR-ORD-08, NFR-TST-02.

| Step | What | Result |
|------|------|--------|
| 1 | The phase documents: requirements, design, roadmap, journal | `08-ui-for-manual-testing.md`, FR-WEB-04/05/06, FR-ORD-08 |
| 2 | Contract and Order: `GET /orders?scope=all&status=` | `order.openapi.yaml`, Order tests (including `403` for a customer) |
| 3 | SPA: client types from the contracts, "Add to basket", the basket page, the counter in the header | FR-BSK-01/05 in the UI |
| 4 | SPA: checkout, my orders, the order page with polling and cancellation | FR-WEB-01 closed |
| 5 | SPA: the order admin — the list, a page with the saga/reservation/payment, completion | FR-WEB-04 |
| 6 | SPA: stock in the product admin, Dev tools | FR-WEB-05/06 |
| 7 | E2E through the browser: basket → `Completed`, cancellation after payment | NFR-TST-02 |
| 8 | The manual check runbook + a live run of all scenarios with telemetry, the phase close | `docs/runbooks/manual-walkthrough.md` |
| 8a | The phase review: the batch stock read (`listStock`), the live run findings in the documents | `inventory.openapi.yaml`, Inventory tests, docs/06/07/08 |

**Exit:** all scenarios from the [manual check table](08-ui-for-manual-testing.md#manual-check-scenarios) are walked through in the browser on the local environment and end in the expected state in the UI; a trace is found in Aspire Dashboard for each; the UI E2E are green together with the existing API E2E; web coverage ≥ 80%. Done (checked at the phase close, PR-0098): seven scenarios walked through in the browser on the local cluster (success and cancellation after payment by the UI E2E, the other five by hand, the saga deadline with `Order__Saga__Timeout=00:01:00` and payment-api switched off), a chain of traces found in Aspire Dashboard for each, the deadline also by the logs; the full E2E suite 16/16 (two runs in a row); web — 148 tests, coverage 96.5%. The phase review found a regression: one stock read per row of the product admin, together with the header requests, pushed the E2E suite over the Gateway limit (`429`) — fixed by the batch read. The live run corrected the documents: how the saga traces work (a child span, not a span link), the outcome of a cancellation before payment in the `Timeout` mode (the payment is `Failed`, not "none", [07](07-order-saga.md#scenarios-and-final-state)).

## Phase 7. Azure

**Goal:** see the system in the cloud and work with OpenTelemetry on a real backend — **at minimal cost**.
**Before the start (all items are mandatory):**
- a **numeric budget** is approved (NFR-CST-01), a budget alert is set up;
- based on the phase 5 resource table, a node size is chosen or the set of components is reduced (one small node will almost certainly not hold the whole system);
- the cost pre-flight per [05-cost-policy.md](05-cost-policy.md) is done and the owner's explicit confirmation is received.
- `base` is fit for the cloud (the review findings at the phase 5 close, PR-0077): the Keycloak realm with dev-only client secrets and users is moved from `base` to `overlays/local`; `NetworkPolicy` (default-deny + permissions per service) and `securityContext` (non-root, no escalation, `drop: [ALL]`); images pinned by digest; `Gateway__TrustedProxy` (the CIDR of the Docker Desktop pod network) overridden in the overlay; `overlays/azure` does **not** include the patch `payment-fake-provider.yaml` — the fake provider switch is protected only by configuration (security review of phase 6, step 6); Kafka has authentication (SASL/TLS) and write ACLs per service — right now anyone who can write to `payments.payment.v1` can move a confirmed order to `Paid` without a charge (security review of phase 6, step 7).

**Content:** Bicep, AKS (sized by the measurement), choosing the telemetry backend, deployment from CI, mandatory teardown.
- Background telemetry noise behind an environment flag: `Observability__Tracing__DropNoise` (default `false` — locally everything is written; only `overlays/azure` switches it on). With the flag on, the spans of the `/health/*` probes are not written (a `Filter` in `AddAspNetCoreInstrumentation`), nor the `SELECT` of the outbox polling (`SuppressInstrumentationScope` only around the query in `OutboxRelayService` — the `<topic> publish` spans and the `UPDATE` of a non-empty pass stay, NFR-OBS-02 does not break). Why: when idle, each API produces ~18 HTTP probe spans per minute, and order/inventory/payment another ~30 outbox polling spans; in Azure Monitor data ingestion is paid. The saga sweeper is not suppressed (little noise, needed when investigating cancellations). Before the code — an NFR in the observability section and a line in [04](04-engineering-handbook.md); the alternative is the `filter` processor of the OTel Collector in AKS (no code change, but an empty outbox poll cannot be told from a non-empty one).
**Requirements:** NFR-CST-01.
**Exit:** the system is brought up in AKS from Bicep; the resource group is fully deleted with one command; the actual costs are recorded.

## Phase 8. Polyglot storage

**Goal:** see MongoDB and Elasticsearch in action.
**Content:** catalog search on Elasticsearch (a projection from events), MongoDB for a fitting case (for example, the notification history or reviews), the Notification service.
**Requirements:** FR-CAT-04, FR-NTF-01.
**Exit:** search works and is updated from events; the choice of stores is recorded in an ADR.

## Backlog

A guest basket merged on sign-in (FR-BSK-06); direct bearer calls to the Gateway for non-browser clients, when a real client appears (the conditions: [ADR-0014](adr/0014-spa-auth-bff-and-service-auth.md), the clarification of 2026-12-01; after the audience validation); analytics of abandoned baskets; reviews and ratings; discounts and promo codes; CQRS/event sourcing for orders; a service mesh; GitOps (Argo CD/Flux); feature flags; a concurrent outbox relay in `BuildingBlocks.Messaging` (`FOR UPDATE SKIP LOCKED`) — removes the HPA ban for `order-api` and `inventory-api` (phase 6, PR-0081); Gateway BFF sessions in Redis + shared DataProtection keys — removes the HPA ban for `gateway` and the sign-out on a rolling update (phase 5, PR-0073). Per-request balancing Gateway → API (a headless `Service` + YARP DNS destinations or a service mesh) — `PooledConnectionLifetime` spreads the load only on average over time (phase 5, PR-0076); a Kafka healthcheck in `docker-compose.yml` without starting a JVM on every check (phase 5, PR-0076). Review findings of phase 6 step 4 (PR-0081), LOW: an upper limit on the number of lines in `order.created` (`maxItems` in the schema and a check in Order/Inventory — right now a 1 MB message gives ~10–20 thousand locked rows) and an upper limit for `PUT /stock`; a consumer without retries for errors that are known to be deterministic (a broken event now goes through all attempts with backoff and only then to the DLQ, delaying the partition). Review findings of step 5 (PR-0082): `ValidateAudience=false` in all services — any realm token with the `admin` role passes (right now no service account has it; fixed by a Keycloak audience mapper, before phase 7); cleaning `processed_messages` by age (longer than the Kafka retention) in Order and Inventory; parsing `sub`/`realm_access` without exceptions (`TryParse`, `context.Fail`) — right now a malformed but signed token gives `500`, not `401`. Review findings of step 7 (PR-0084): Order checks the amount and currency of `payment.succeeded` against the order amount (defense in depth next to the Kafka ACLs); the saga handlers reject an event that came from a topic other than their own (right now a handler is chosen only by `eventType`); shared E2E helpers `e2e/support/bff.ts` instead of copies in `checkout.spec.ts`/`basket.spec.ts`. Review findings of step 10 (PR-0087): the saga deadline takes the 100 oldest overdue sagas, and if all 100 fail on every pass (corrupted data), the others will never be cancelled — a cursor past the failed ones is needed (the step 5 deadline had the same flaw with ≥100 failed ones); a participant's reply is not tied to the command (`reservation.released`/`payment.refunded` with the right `orderId` closes the wait even if it is not a reply to the command that was sent) — together with Kafka authentication (phase 7), send and check the command id; `LogSweepFailed`/`KafkaConsumerService` write the whole exception (Npgsql/EF messages may contain connection details) — decide once for all services that the type and a cleaned message are enough (NFR-SEC-06); an index `(state, updated_at)` for finding stuck compensations, if the table grows. A review finding of step 11 (PR-0088), LOW: upper limits on `quantity` and on the number of items in `reserve-stock` (schema + the Inventory parser) — a continuation of the step 4 finding about `order.created`. The live run of step 11: the command topics are created automatically on the first write, and a consumer sees `Unknown topic or partition` at startup — the consumed topics are created at deployment since PR-0103 (docs/04 "Kafka topics"); left for phase 7 (`auto.create.topics.enable=false`): create their `.dlq` at deployment too. Review findings of phase 6.1 step 2 (PR-0091), LOW: `403` in Order (both the `AdminOnly` policy and `Results.Forbid()`) is returned with an empty body, while the contract promises `application/problem+json` — a `UseStatusCodePages`/handler is needed for all services at once; an audit of the admin reading other users' orders (the admin's `sub`, `scope`, `status`, without the order contents); an index `orders (status, created_at)`, if the admin list with a filter becomes slow. Findings of the idempotency fix (PR-0102): before phase 7, a follow-up migration that fills `order_idempotency_keys.user_id` from `orders` once more and drops the zero default of the column (the default lets a replica of the previous version write keys during the rollout, but the new version does not find them); cleaning keys older than 24 hours; two checkouts of the same basket with **different** keys at the same time (two tabs) create two orders — the key does not protect from this, a basket version in the order request would. Findings of phase 6.1 step 4 (PR-0093): the live run: after pods restart, the consumers see `Unknown topic or partition` and pick the topic up only after `topic.metadata.refresh.interval.ms` (5 min by default) — an order stood in `Confirmed` for several minutes with the charge already done (the same as the item about creating topics at deployment; closed by PR-0103 for a fresh deployment — CI failed on it; still open: a topic deleted or added while the services run — then reduce the metadata refresh interval); LOW: `AuthNav` builds the sign-in/sign-out `returnUrl` from `window.location` at render, and the header does not re-render on a route change — sign-out returns to the page that was open when the header loaded; the SPA query cache is not tied to the user (right now sign-in/sign-out is always a full navigation). Review findings of phase 6.1 step 5 (PR-0094), LOW: a `404` for the reservation/payment/saga is treated as "not yet" by the status alone — a Gateway routing `404` (not problem+json) would look the same; distinguish by the `code` from the ProblemDetails; the focus is lost after "Complete"/"Cancel" (the button unmounts when the status changes) — move the focus to the status; the list of all orders is not polled and has no refresh button; the customer `OrderPage` still replaces a shown order with an error on a failed repeated poll (fixed on the admin page). Review findings of step 6 (PR-0095): MEDIUM — the fake provider switch is protected only by configuration (`Payment__FakeProvider__AllowRuntimeOverride`; compose sets `true` hard) — payment-api should refuse to start with the switch on in `Production`, plus a CI check that only `overlays/local` turns the flag on (complements the phase 7 item about `overlays/azure`); LOW: handle `401`/`403` on an expired session once, at the level of the request client (the items about 20 stock cells and the stock `404` are removed by the batch read in PR-0098 — the stock `404` is no longer read). Findings of the phase 6.1 close (PR-0098), LOW: strict UUID parsing in all services — `Guid.TryParseExact(…, "D")` instead of `Guid.TryParse`, which accepts `{…}`, `(…)` and 32 digits without hyphens, while the contracts promise `format: uuid` (together with it — an upper limit on the number of parameter repeats; right now only the Kestrel query string limit of 8 KB holds it); the live run confirmed the stale `returnUrl` in the header (the PR-0093 item) — on the basket page "Log out" led to a product card opened earlier; each full page load costs 3–5 header requests (`/bff/user`, the basket, the Dev tools probe for an admin), and the admin order page polls 4 reads every 2 s — as the UI grows, count the Gateway limit budget before, not after; Payment saves the payment only after the provider answers, so while the charge is in progress `getPayment` answers `404` (the UI and the contract now explain this) — a `Processing` status in Payment would make a charge in progress visible. Review findings of NFR-REL-03 (PR-0099): during a Redis outage every cache call writes a warning (up to two per request) — limit the rate or add a circuit breaker for the cache (state shared by the process, the repository is scoped), which would also remove up to ~2 s of delay per request with a hung Redis (MEDIUM); a cache error counter by exception type, so that a permanent error (`NOAUTH`, `OOM`) does not hide behind a "miss"; a broken cache entry (`JsonException`) gives `500` until the TTL expires — treat it as a miss and delete it; Redis without a password and TLS — a password or a NetworkPolicy in phase 7 (only Basket may write to the cache); the Redis client timeouts (1 s) are hard-coded, and they can be changed only by a new deployment.
