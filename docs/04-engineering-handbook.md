# 04. Engineering Handbook

Status: Draft · Updated: 2026-11-29

## Repository (monorepo)

```
MicroMart/
├── CLAUDE.md
├── docs/                 documentation, adr/, api/ (contracts), runbooks/
├── src/
│   ├── Gateway/
│   ├── Catalog/
│   ├── Basket/ ...       one folder per service
│   └── BuildingBlocks/   a minimum of shared code (infrastructure only, no domain logic)
├── web/                  React SPA
├── deploy/
│   ├── compose/
│   ├── k8s/
│   └── azure/            Bicep (only after the cost pre-flight)
└── tests/                end-to-end and contract tests
```

We keep the code shared between services to a minimum: only infrastructure things are shared (telemetry, health, auth setup). Domain models and DTOs are not shared: contracts are described by schemas.

The solution-level files are created in phase 1: `global.json` (the SDK version), `Directory.Build.props` (shared settings, analyzers), `Directory.Packages.props` (package versions in one place), `nuget.config`. Already present: `.gitattributes` (LF everywhere, otherwise shell scripts break in Linux containers), `.editorconfig`.

## Secrets and configuration

- Secrets only in environment variables or a secret manager; they do not get into git. The repository has an `.env.example` without values.
- Local dev passwords (databases, Keycloak) are allowed in compose, the realm file and `deploy/k8s/overlays/local` **only** with an explicit `dev-only` mark, and are not used anywhere except the local environment (NFR-SEC-05).
- For .NET locally: `dotnet user-secrets` or `.env`, not `appsettings.json` with values.

## Git

- The main branch `main` is protected from direct pushes (once there is a remote).
- Branches: `feat/<id>-<slug>`, `fix/...`, `docs/...`, `chore/...`.
- Commits: `<type>: <description>` (feat, fix, refactor, docs, test, chore, perf, ci). The body has the requirement IDs, for example `FR-CAT-01`.
- One logical step per commit. Document and code changes of one step are committed together.

## Code standards

- **.NET:** the current LTS SDK version, `nullable enable`, `TreatWarningsAsErrors`, analyzers, `.editorconfig`, minimal API or controllers (decided at the start of phase 1).
- **React:** TypeScript strict, Vite, ESLint + Prettier, tests on Vitest + Testing Library.
- **General:** immutability by default; files up to 800 lines, functions up to 50; early returns instead of deep nesting; explicit error handling; validation at the boundary.
- **API:** REST/JSON, versioning in the path (`/api/v1/...`), errors in the RFC 9457 format (`application/problem+json`).
- **Language:** identifiers, code comments, log messages, documents and commit messages are in plain English ([ADR-0023](adr/0023-english-repository-language.md)); a comment that cites a document quotes its English heading.

## Testing

| Level | Tools | What we check |
|-------|-------|---------------|
| Unit | xUnit, Shouldly, NSubstitute (not FluentAssertions 8+: a paid licence) | The domain and use cases, without I/O |
| Integration | Testcontainers (PostgreSQL, Redis, Kafka) | Repositories, migrations, endpoints, consumers |
| Contract | OpenAPI validation, event schema checks | Compatibility of contracts between services |
| E2E | Playwright | Critical user scenarios |
| Load | k6 | Phase 5 |

The way of working: TDD (the test first, then the implementation). The coverage threshold is 80%.

## Observability and resilience (phase 4)

The basis: NFR-OBS-01/02, NFR-REL-01/02, NFR-SEC-06, [02-roadmap.md](02-roadmap.md#phase-4-observability-and-resilience), [ADR-0019](adr/0019-local-telemetry-backend.md). The DLQ/retry conventions for Kafka consumers and `traceparent` in the message headers are already recorded in [docs/06](06-api-and-event-conventions.md#delivery-and-consumers); here is the rest: the OpenTelemetry SDK, Polly, the semantics of health checks.

### OpenTelemetry

- Shared code (docs/04 allows this for infrastructure, unlike the domain/DTOs): `src/BuildingBlocks/BuildingBlocks.Observability` — one `AddMicroMartObservability(builder, serviceName, configureTracing?, meterNames?)`, plugged into all services and the Gateway. We do not copy it per service, like `HttpCatalogClient` (that was a domain decision through ADR-0013, this is pure infrastructure). `configureTracing` is an optional extension point of `TracerProviderBuilder` (Npgsql tracing where there is a database; the Kafka `ActivitySource` where the service publishes/consumes events — see below); `meterNames` is the same point for the service's own `System.Diagnostics.Metrics.Meter` (for example, the DLQ counter in Inventory).
- `resource.service.name`: `catalog-api`, `basket-api`, `order-api`, `inventory-api`, `payment-api`, `gateway` (the same as the container name in compose).
- Export: OTLP/gRPC to Aspire Dashboard, the address through the standard SDK environment variable `OTEL_EXPORTER_OTLP_ENDPOINT` (not our own variable — less code in BuildingBlocks).
- Traces: the ASP.NET Core instrumentation (incoming HTTP) + `HttpClient` (outgoing between services) + Npgsql — all three come from the ready-made `OpenTelemetry.Instrumentation.*` packages, without manual code. Confluent.Kafka has no OTel integration of its own — the producer (`BuildingBlocks.Messaging.KafkaEventPublisher`, called from the outbox relay) creates the span `<topic> publish` by hand and injects `traceparent` into the message headers (`BuildingBlocks.Observability.KafkaTraceContext`); the consumer (`BuildingBlocks.Messaging.KafkaConsumerService`) restores the context from the headers and creates a child span `<topic> process` (this implements NFR-OBS-02 "traces... across Kafka" — publishing from the outbox runs on a separate background timer, not in the context of the original HTTP request, so this trace does not continue the browser checkout request but starts anew from `<topic> publish`; see also the roadmap [phase 4](02-roadmap.md#phase-4-observability-and-resilience)). The DLQ path got no tracing — an accepted gap, not a silent oversight (PR-0062).
- Metrics: the built-in ASP.NET Core/HttpClient/runtime metrics cover RED (rate/errors/duration) without manual instrumentation, with one exception — `BuildingBlocks.Messaging.MessagingTelemetry` (the counter `micromart.kafka.dead_lettered`, the tag `topic`) for DLQ monitoring, the only manual `Meter` in the codebase. A service that publishes or consumes events plugs `MessagingTelemetry.ActivitySourceName` into `configureTracing` and `MessagingTelemetry.MeterName` into `meterNames`.

### Messaging (BuildingBlocks.Messaging, since phase 6)

The outbox, publishing and the consumer loop are infrastructure, the same for Order, Inventory and Payment, so since phase 6 this is the shared project `src/BuildingBlocks/BuildingBlocks.Messaging` (before that it lived in Order and Inventory separately). **Only the code** is shared: each service has its own `outbox_messages`/`processed_messages` tables, in its own database (NFR-ARC-01); event DTOs are not shared — each handler parses `data` by the schema from `docs/api/events/schemas`.

- Publishing: `AddKafkaProducer` + `AddOutboxRelay<TDbContext>(new OutboxRelayOptions(interval, eventType → topic))`; `modelBuilder.AddOutboxMessages()` in `OnModelCreating`.
- Consuming: `AddKafkaConsumer(bootstrap, groupId = the service name, topics)` + `AddMessageHandler<THandler>("event.type")` for each type handled; `modelBuilder.AddProcessedMessages()` for deduplication. `KafkaConsumerService` reads `eventType` from the envelope and calls the handler of that type in a new DI scope; a type without a handler is acknowledged with no action ([docs/06](06-api-and-event-conventions.md#delivery-and-consumers)); a non-envelope is a processing error (retries → DLQ).
- A handler (`IMessageHandler`) is idempotent by `EventId`: the `ProcessedMessage` insert is in the same transaction as the effect.
- Logs: `ILogger` + `OpenTelemetry.Extensions.Logging` — `traceId`/`spanId` get into every line automatically through the OTel logging provider. We do not introduce a separate logger (Serilog and the like) — it is not needed.
- NFR-SEC-06: email/address and other personal data are not passed as the value of a log message or a span attribute in any new log/span of this phase — only neutral identifiers (`userId`, `orderId`, `productId`). Checked by `security-reviewer` for each step that adds logging/tracing around user data.

### Polly (resilience of outgoing calls)

- Library: `Microsoft.Extensions.Http.Resilience` (Polly v8 on top of `HttpClient`, `AddStandardResilienceHandler`) — not bare `Polly`, less of our own code on top of the standard set of policies.
- One set of parameters for all outgoing HTTP between services (Basket→Catalog, Order→Basket, Order→Catalog): an attempt timeout of 5 s, up to 3 retries with exponential backoff+jitter, the circuit breaker opens at ≥50% errors on a sliding window of ≥10 calls in 10 s, the half-open state after 30 s.
- Degradation when the circuit is open or the dependency fails — the decision is made per call, not universally:
  - **Basket enrichment** (`Basket → Catalog`, a read): a full Catalog failure is treated the same as the already coded case "the product is not in the response" (PR-0046) — all rows `isAvailable=false`, without price/name, `200` rather than `500` (NFR-REL-02: Catalog going down does not bring Basket down).
  - **Checkout** (`Order → Basket`/`Order → Catalog`, a write): a fake order cannot be put together — a dependency failure returns `503` (`application/problem+json`, the code `order.dependency.unavailable`), without creating the order and without committing the outbox record.
- **A non-HTTP call (Payment → the fake provider, phase 6):** the provider is called in-process, not through `HttpClient`, so `AddStandardResilienceHandler` does not apply. The same Polly v8 through `Microsoft.Extensions.Resilience` (`AddResiliencePipeline`, metrics under the `Polly` Meter): an attempt timeout of 5 s, up to 3 retries, exponential backoff with jitter. **No circuit breaker** — for why, see [docs/07](07-order-saga.md#payment-fake-provider-and-refunds).
- Health checks: the readiness of a service whose circuit breaker to a dependency is open is marked `Degraded` (not `Unhealthy`) — the service stays in rotation (it has a degraded but working path), but this is visible in `/health/ready` and in Aspire Dashboard.

## Kubernetes (phase 5)

The basis: NFR-PERF-01, [02-roadmap.md](02-roadmap.md#phase-5-kubernetes-locally), [ADR-0020](adr/0020-k8s-manifest-tooling.md) (Kustomize). The local cluster: **Docker Desktop Kubernetes** (already installed with Docker Desktop, no separate `kind` binary is needed). The phase hardly changes the service code — it is mostly deployment; the exception is the Gateway (YARP), which has three new configuration parameters caused by the cluster topology: `Gateway:TrustedProxy` (PR-0070), `Gateway:TrustedProxyHops` (PR-0072), `Gateway:UpstreamConnectionLifetimeSeconds` (PR-0076). The source of truth for environment variables and the dependency order is the existing `deploy/compose/docker-compose.yml`.

### Manifest structure

```
deploy/k8s/
├── cluster/              cluster infrastructure outside the Kustomize application (GatewayClass, metrics-server)
├── install-cluster-infra.sh  installs Envoy Gateway, GatewayClass and metrics-server (pinned versions) — once per cluster
├── deploy-local.sh       build images → registry → apply overlays/local → wait for Jobs/Deployments
├── base/                 shared Deployment/Service/ConfigMap/PVC, without secrets and without concrete resources
│   ├── namespace.yaml    the micromart namespace (the only one - the phase introduces no multi-tenancy)
│   ├── <component>/      kustomization.yaml + deployment.yaml + service.yaml (+ pvc.yaml where persistence is needed)
│   └── kustomization.yaml
└── overlays/
    └── local/            secretGenerator (dev-only values), resources requests/limits, HPA, Gateway + HTTPRoute
        └── kustomization.yaml
```

`overlays/azure` is not created now — per ADR-0020 it appears only before phase 7, when there is something to patch in it.

### Images

**Corrected after the live start (step 5, PR-0071):** the assumption "the same Docker daemon — no registry needed" turned out to be wrong for this machine — `docker info` shows the containerd image store (`driver-type: io.containerd.snapshotter.v1`), where images from `docker build` go into the `moby` namespace, while the kubelet looks in `k8s.io`; `imagePullPolicy: Never` consistently gave `ErrImageNeverPull` although `docker images` showed the image. The solution is a local throwaway registry container (`registry:2.8.3`, published **only on loopback** `127.0.0.1:5000`, started by `deploy/k8s/deploy-local.sh` when needed; the registry has no authentication and no TLS, and all Deployments pull images with `imagePullPolicy: Always`, so publishing on `0.0.0.0` would let anyone on the LAN replace an image that starts on the next rollout — found by `security-reviewer` at the phase close, PR-0077; the Docker Desktop kubelet reaches the loopback registry as `localhost:5000`, checked live): the image is built and pushed there (`docker build ... -t localhost:5000/micromart/catalog-api:local . && docker push localhost:5000/micromart/catalog-api:local`), the manifests refer to `localhost:5000/micromart/<service>:local` with `imagePullPolicy: Always` (not `IfNotPresent` — the `:local` tag is reused on every rebuild, a guaranteed fresh pull is needed). The Dockerfiles do not change (the same as for compose). This is exactly the form phase 7 will introduce for ACR anyway — the local registry is not a random stopgap but the same pattern ahead of time.

### Secrets and configuration

- Non-secret environment variables (service addresses, `OTEL_EXPORTER_OTLP_ENDPOINT`, `Authentication__Keycloak__*` without the secret) go directly into the Deployment `env` in `base/<component>` (as in compose); there are no separate `ConfigMap`s for them; the only `ConfigMap` is the Keycloak realm (`configMapGenerator`). *Clarified at the phase close (PR-0077): the original convention named ConfigMap.*
- Database passwords, Keycloak client secrets — a `Secret` built by `secretGenerator` in `overlays/local/kustomization.yaml` with the same dev-only values as already in `docker-compose.yml` (one set of values, no diverging credentials between local development environments).
- `base/` has no `Secret` objects, **but it is not free of dev-only values:** `base/keycloak/micromart-realm.json` (a copy of the compose realm) contains client secrets and the passwords of the demo users (`*-dev-only`), and Keycloak takes the client secrets from the realm, not from the overlay Secret. Locally this is acceptable (NFR-SEC-05: the values are marked dev-only), but `overlays/azure` (phase 7) cannot inherit this realm — before phase 7 the realm moves to `overlays/local`, and for Azure it is imported with values substituted from environment variables. *Found by `security-reviewer` at the phase close (PR-0077).*

### Persistence

PostgreSQL (one per service + Keycloak) and Kafka get a `PersistentVolumeClaim` without an explicit `storageClassName` (the cluster's default StorageClass is used — on Docker Desktop Kubernetes this is `standard`, the provisioner `rancher.io/local-path`; the same choice works without changes in AKS in phase 7). Redis and Aspire Dashboard have no PVC, as in compose (a cache and a dev tool, losing the data is not critical).

### Migrations and seed

Compose uses `depends_on: condition: service_completed_successfully` for one-off containers (`*-migrator`, `catalog-seeder`) — a Kubernetes Deployment has no such waiting primitive. Migrations and seed become `Job` resources. Kustomize cannot order things, so `deploy/k8s/deploy-local.sh` applies the whole overlay (the Jobs and the Deployments at the same time), then waits with `kubectl wait --for=condition=complete` on the Jobs and `rollout status` on the Deployments: until the migration has run, the API pod does not pass readiness (`/health/ready` checks the database) and gets no traffic, and on failure it restarts — this is the replacement for `service_completed_successfully`. *Clarified at the phase close (PR-0077): the original convention described a strict order "Job → wait → apply Deployment"; what is implemented is an order through waiting for readiness.* The EF Core migrations and the seed are already idempotent (PR-0011, PR-0012) — an accidental rerun of a Job is not dangerous.

### Kafka topics

Every topic that a service subscribes to is created before that service starts (PR-0103): `inventory.commands.v1`, `payments.commands.v1`, `inventory.reservation.v1`, `payments.payment.v1` — one partition, replication factor 1, as the broker would create them itself. The reason: with auto-creation, a topic appears only on the first write. A consumer that subscribed before that gets `Unknown topic or partition` and is assigned the topic only on its next metadata refresh (`topic.metadata.refresh.interval.ms`, 5 minutes by default). On an empty broker an order then stays `Confirmed` for minutes after the charge (docs/07, step 11).

- Compose: the one-off container `kafka-init` (the `apache/kafka` image, `kafka-topics.sh --create --if-not-exists`); `order-api`, `inventory-api` and `payment-api` wait for it with `service_completed_successfully`.
- Kubernetes: the `Job` `kafka-topics` in `base/kafka`. Readiness does not help here, because a consumer pod is ready without its topics. So `deploy-local.sh` waits for this Job **before** `rollout restart`: the restarted pods subscribe when the topics already exist. A plain `kubectl apply -k` without the script leaves the consumers of a brand-new cluster with the 5-minute delay.
- The list of topics is written twice (compose and the Job) — the same duplication as the rest of the compose and k8s configuration. A new consumed topic is added to both.
- `--if-not-exists` makes a rerun harmless; the topics live in the Kafka volume/PVC.
- The `.dlq` topics are not in the list: no service consumes them, and the broker creates them on the first write. Phase 7 switches auto-creation off and adds them (roadmap).

### Probes

All five .NET services already expose `/health/live` (the process is alive) and `/health/ready` (ready to take traffic, including degraded database/dependencies — `Degraded` does not fail readiness, see phase 4) on port 8080 — no new endpoints are needed for the probes. `livenessProbe` → `/health/live`, `readinessProbe` → `/health/ready`.

**Kafka (step 10, PR-0076):** the check `kafka-broker-api-versions.sh` starts **a separate JVM** on every call — as readiness (10 s) and liveness (15 s) it used ~250m CPU constantly with an idle broker (measured with `kubectl top` + `top -H` in the container). The full protocol check stays only in `startupProbe` (it runs until the first success and never again), `readinessProbe`/`livenessProbe` are a `tcpSocket` on 9092. The same healthcheck in `docker-compose.yml` costs the same — outside the scope of phase 5, in the backlog.

### Rolling update

The goal is a rolling update without downtime for the stateless HTTP components on the request path: `web`, `gateway`, `catalog-api`, `basket-api`, `order-api`, `inventory-api` (step 8, PR-0074); since phase 6 also `payment-api` (the same strategy, an admin API).

- **The strategy, explicitly:** `RollingUpdate` with `maxSurge: 1`, `maxUnavailable: 0` — a new pod comes up and passes readiness **before** the old one is removed. For 1–3 replicas the default (25%/25%) rounds to the same, but the explicit setting does not depend on the number of replicas (HPA or manual) and documents the intent.
- **A pause before SIGTERM:** `lifecycle.preStop.sleep: 5s` (a native kubelet action, not `exec sleep` — no shell is needed in the image). Removing the pod from the endpoints (Envoy, kube-proxy) and sending SIGTERM happen **in parallel**; without the pause the process closes its listener while the proxies are still sending traffic to it. The pause is part of `terminationGracePeriodSeconds` (30 s by default): after it there are 25 s left for a normal shutdown (`nginx-unprivileged` has `STOPSIGNAL SIGQUIT` — graceful). In .NET `HostOptions.ShutdownTimeout` is 30 s by default, that is, more than what is left: if a background service hangs on stop, the kubelet's SIGKILL finishes the pod, not the host timeout. Right now this does not matter (stopping takes seconds), but if the pause grows or long background tasks appear, `terminationGracePeriodSeconds` must be raised with it.
- **Check:** ~8 RPS from inside the cluster through Envoy on `GET /api/v1/products` (below the rate limit of 100/10 s for one client) during `kubectl rollout restart`. Before the change (one run each): `gateway` — 2×`502` + 1 dropped connection out of 637, `web` — 2×`503` out of 680, `catalog-api` — 0 out of 669 (the race is non-deterministic). After: 5 runs (`gateway`×2, `web`×2, `catalog-api`×1), 3372 requests — not a single non-`200`.
- **Residual risk:** only an idempotent `GET` was checked. A keep-alive connection to the old pod that is closed after the pause could in theory break a request in flight; YARP does not retry non-idempotent requests (`POST` to `basket-api`/`order-api`). It did not show up in the measurement.
- **"Without downtime" is about HTTP, not background processing:** for `order-api` (outbox relay) and `inventory-api` (Kafka consumer) a rolling update is safe (idempotency, NFR-ARC-04; the consumer closes normally and leaves the group), but the consumer group rebalance gives a short pause in event processing.
- **Out of the goal, deliberately:** `postgres-*` and `kafka` — `Recreate` (ReadWriteOnce PVC), downtime on update by design; `keycloak`, `redis`, `aspire-dashboard` — singletons without HA. A rolling update of `gateway` has no HTTP downtime, but it **signs users out** (the BFF sessions are in the process memory, see "HPA" below).

### Cluster entry point (Gateway API)

**Changed before implementation (step 6, [ADR-0021](adr/0021-cluster-entry-gateway-api.md)):** the original PR-0067 convention named ingress-nginx + `Ingress`; ingress-nginx is retired (EOL since March 2026, no security fixes), so the **Gateway API** with the **Envoy Gateway** controller is used.

- Cluster infrastructure (`deploy/k8s/install-cluster-infra.sh`, once per cluster, outside the Kustomize application — just as Aspire Dashboard in phase 4 was not part of the service code): Envoy Gateway `v1.8.3` with the official `install.yaml` through `kubectl apply --server-side` + `GatewayClass envoy` (`deploy/k8s/cluster/`).
- `overlays/local`: one `Gateway` `micromart` (HTTP :80) and two `HTTPRoute`s:
  - `micromart.local` → `Service web` (nginx inside `web` keeps proxying `/api/v1`, `/bff` to the Gateway (YARP), as in compose — the `web/` code does not change);
  - `keycloak.micromart.local` → `Service keycloak:8080` — the browser goes here on the login redirect (the role of `localhost:8081` from compose; the PR-0069 lesson). The management port 9000 is not exposed.
- The Gateway (YARP) is **not** exposed directly through the entry point — stricter than compose, but closer to NFR-ARC-02 ("the browser talks to only one origin").
- The proxy chain: browser → Envoy → nginx `web` → Gateway (YARP). The Gateway (YARP) trusts exactly two `X-Forwarded-For` hops (`Gateway__TrustedProxyHops=2`, 1 by default in compose): otherwise the client for rate limiting (NFR-SEC-03) becomes the IP of the Envoy pod — checked live before the fix. A limitation of the local environment: Docker Desktop SNATs the traffic from the host, so all clients from this machine are seen as one address (`172.18.0.5`) and share one rate limit budget — important for k6; in AKS (phase 7) the real client IP is kept through `externalTrafficPolicy: Local` on the Envoy Service.
- Envoy Gateway publishes its `Service` of type `LoadBalancer`; Docker Desktop exposes it on `localhost:80`. The host names are a line in `hosts` (`127.0.0.1 micromart.local keycloak.micromart.local`), printed by `deploy-local.sh`.

### Resources (requests/limits)

They are set in `overlays/local` (the `resources.yaml` patches), not in base — the values depend on the environment; in phase 7 `overlays/azure` sets its own from the table in `docs/runbooks/resource-footprint.md` (step 10).

- **`requests` (CPU and memory) — on every container**, from a measurement (`kubectl top` when idle, then under k6 load), not by eye. Without `requests` HPA cannot compute utilisation, and the scheduler does not know how much room a pod takes.
- **A memory limit — on every Deployment container:** protection of the node from a leak. For .NET it also sets the GC heap ceiling (75% of the container limit by default), for the JVM (Kafka, Keycloak) the default heap size, so their limit is chosen with a margin over the measured value.
- **No CPU limit** (deliberately): CFS throttling when the quota runs out shows up as latency spikes — exactly the p95 of NFR-PERF-01. Fairness between pods is provided by `requests`.
- The migration/seed Jobs have no resources (the BestEffort QoS class): they are one-off and short, are scheduled without problems when there is no `LimitRange`, but are evicted first when the node runs out of memory — acceptable, the Job restarts (migrations and seed are idempotent).
- The measurement is **with the limits already set**: a limit changes the runtime's behaviour (the GC heap ceiling in .NET, the Keycloak JVM heap as a % of the limit); a measurement "before the limits" overstated consumption up to 2 times.

### HPA

A `HorizontalPodAutoscaler` (`autoscaling/v2`, by CPU, a target of 70% of `requests`, 1–3 replicas) — on `catalog-api` and `basket-api` (`inventory-api` — until phase 6, see below); not on PostgreSQL/Kafka/Keycloak/Redis (stateful or singletons — horizontal scaling for them is outside the scope of this phase). Metrics come from `metrics-server` `v0.9.0` (Docker Desktop Kubernetes does not install it by default — it is installed by `install-cluster-infra.sh` declaratively from `deploy/k8s/cluster/metrics-server/`; only locally the flag `--kubelet-insecure-tls` is needed, because the self-signed kubelet certificate in a kind cluster does not contain the node IP).

**Balancing to new replicas (step 10, PR-0076):** the Gateway (YARP) keeps keep-alive connections to the API `Service`, and kube-proxy balances **connections**, not requests — under constant load the connections are never idle and stay on the pods that existed before the scale-up. Measured at k6 100 RPS: after 1→3 all 4 Gateway connections were on the old pod (192m CPU), the new ones had 0 (14–19m, only probes). HPA added replicas, but no traffic went to them. The owner's decision: `Gateway:UpstreamConnectionLifetimeSeconds` (30 by default) → `PooledConnectionLifetime` of the YARP `SocketsHttpHandler`: a connection older than this period is not reused, kube-proxy spreads the new one across all ready pods — a new replica gets traffic within 30 s at most. The price is one new TCP connection per pool every 30 s. **Checked live, with a caveat:** the connections now move between pods (measured 40 and 85 s after the scale-up: 1/0/2 → 0/4/0 connections), but at 100 RPS and ~3 ms latency YARP uses one active connection almost all the time — the traffic jumps **entirely** from pod to pod every ~30 s (CPU 135/15/61m → 2/193/36m). On average over time the load is spread (this is what HPA sees), at any given moment it is not. Per-request balancing — through a headless `Service` + YARP DNS destinations or a service mesh — is in the backlog; it is not needed for NFR-PERF-01 (one pod holds 100 RPS at ~190m and p95 5 ms).

**No HPA, exactly 1 replica** (PR-0073, both items in the roadmap backlog):

- **`order-api`** (the owner's decision): `OutboxRelayService` selects unsent messages without a lock, two replicas would send the same events — correctness is kept (at-least-once + idempotent consumers, NFR-ARC-04), but duplicates would become the norm. Removed by a concurrent relay (`FOR UPDATE SKIP LOCKED`).
- **`inventory-api`** (the owner's decision, phase 6, PR-0081): since phase 6 it publishes `reservation.*` through the same `OutboxRelayService` — the same rule as for `order-api`. HPA is removed; nothing is lost: with one partition of the input topic (since the orchestration, `inventory.commands.v1`, ADR-0022) extra consumer replicas would be idle anyway, and the HTTP load on Inventory is admin-only. Removed by the same concurrent relay.
- **`payment-api`** (phase 6, step 6): from the very start the same `OutboxRelayService` (`payment.*`) — the same rule, it never had HPA.
- **`gateway`** (a `code-reviewer` finding): the BFF sessions are stored in the process memory (`InMemoryTicketStore`, ADR-0014), each pod has its own DataProtection keys — a request to another replica loses the session, the OIDC callback may fail. A consequence for step 8 too: even a rolling update of the single replica signs all users out. Removed by a session store in Redis + shared DataProtection keys. `basket-api` (the daily cleanup is idempotent) scales safely.

### Load test (k6)

The goal is NFR-PERF-01 literally: the catalog list (`GET /api/v1/products`), p95 < 300 ms at 100 RPS, locally. Along the way, HPA of `catalog-api` scales under this load.

**Changed before implementation (step 9, PR-0075, the owner's decision):** the original convention "k6 from the host against `micromart.local`" is incompatible with NFR-SEC-03: the Gateway rate limit is 100 requests / 10 s **per client** (≤10 RPS from one IP), and Docker Desktop SNATs all traffic from the host into one address — ~90% of the responses would be `429`. The limit is neither weakened nor bypassed: 100 RPS are modelled as load **from many clients**.

- **Distributed k6 inside the cluster:** an Indexed `Job` of 12 `grafana/k6:2.3.0` pods, each one a `constant-arrival-rate` of ~8.3 RPS (at most 84 requests per limit window of 100), 100 RPS in total. Each pod has its own IP → its own rate limit bucket (checked live in PR-0072). The path is complete: Envoy (the Envoy Gateway Service by ClusterIP, `Host: micromart.local`) → `web` → `gateway` → `catalog-api`; only the Docker Desktop SNAT on the host is not included.
- **A separate `loadtest` namespace** — k6 is not part of the application (not in the Kustomize overlay) and must not get into the `micromart` resource measurements (step 10); it is deleted as a whole after the run.
- **A synchronised start:** all pods wait for a common moment `START_AT` (an epoch, set by the start script with a 90 s margin for the image pull), otherwise at the beginning and at the end of the run the total load is below 100 RPS. `START_AT` is taken from the host clock but compared against the Docker Desktop VM clock — the script measures the difference and warns if it is more than 2 s.
- **An exact p95 across all pods:** percentiles do not add up, so each pod writes raw measurements (`--out csv` to stdout), the script collects them from the pod logs and computes p50/p95/p99 (nearest-rank), the share of non-`200` (including network errors with status 0 and `429`) and the number of requests over the combined sample. No k6 thresholds are set in the pods — the verdict is made only on the aggregate.
- **The verdict (exit code 0/1):** PASS if p95 < 300 ms, errors < 1% **and** the load was held — at least 95% of 100 RPS × duration requests (otherwise k6 skipped iterations, and the run went below the target RPS).
- **Running:** `deploy/k8s/k6/run-load-test.sh [seconds]` (180 by default); one run at a time — the namespace of the previous run is deleted at the start. If the run fails, the namespace is kept for investigating the pod logs.
- **Files:** `deploy/k8s/k6/catalog-list.js` (the scenario), `deploy/k8s/k6/job.yaml` (the Job), `deploy/k8s/k6/run-load-test.sh` (namespace and ConfigMap → Job → waiting → the aggregate + watching HPA and a `kubectl top` snapshot under load).
- **Limitation:** k6, Envoy and the system under load share the CPU of one node — this is a measurement of a specific local environment, not a prediction for AKS; it carries over to phase 7 through a repeated run there.

## Definition of Done (for a task)

- [ ] The requirement or ADR the task relies on exists and is current
- [ ] The contract (OpenAPI or event schema) is updated before the code
- [ ] Tests are written, all green, coverage ≥ 80%
- [ ] No secrets, debug output or commented-out code
- [ ] The review is done (the `code-reviewer` agent + the project owner), CRITICAL/HIGH remarks are closed
- [ ] For code with authentication, user input, a database or external calls, `security-reviewer` has run
- [ ] The documentation is in sync with the code
- [ ] For Azure-related changes, the cost pre-flight is done

## Definition of Done (for a phase)

The exit criteria from [02-roadmap.md](02-roadmap.md) are met, the documents and the glossary are updated, the learning conclusions (what we learned, what surprised us) are written at the end of the phase file or in an ADR.

## Working cycle with Claude

1. We discuss and update the document (requirement, ADR, contract).
2. Claude writes the tests, then the code in small steps.
3. Claude explains non-obvious decisions; you ask questions.
4. A joint review: we read the diff together and fix remarks at once.
5. Commit and move on to the next step.

The chat with Claude is in Russian; everything that goes into the repository is in English (ADR-0023). To read a document in Russian, use its copy in `docs/.ru/` (the `/ru` command).

## Local environment

Mandatory: Docker Desktop, .NET SDK (LTS), Node.js LTS, Git. Since phase 5: `kubectl` (comes with Docker Desktop, the version is checked — 1.36.1 with the built-in Kustomize 5.8.1), Kubernetes enabled in the Docker Desktop settings, Envoy Gateway (ADR-0021) and `metrics-server` are installed into the cluster by the script `deploy/k8s/install-cluster-infra.sh` (not through the application's Kustomize manifests — this is cluster infrastructure, not MicroMart). k6 does not need to be installed on the host — it runs as the `grafana/k6` image inside the cluster (`deploy/k8s/k6/run-load-test.sh`). Azure CLI and Bicep are installed only before phase 7.
