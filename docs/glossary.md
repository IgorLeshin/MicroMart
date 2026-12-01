# Glossary

Status: Draft · Updated: 2026-12-01

The "Russian" column gives the Russian word used for the term, to help read the English documents (ADR-0023); "—" means the English term is used as is.

## Architecture and data

| Term | Russian | Meaning |
|------|---------|---------|
| ADR | — | Architecture Decision Record — a record of an architecture decision |
| Aggregate | агрегат | A cluster of domain objects with one consistency boundary |
| Bounded context | ограниченный контекст | A boundary inside which the model and the terms are unambiguous; the basis of service boundaries |
| API Gateway | шлюз | The single entry point for clients: routing, authentication, limits |
| BFF | — | Backend for Frontend — a server-side layer for a specific client; here the Gateway performs the sign-in and keeps the tokens on the server ([ADR-0014](adr/0014-spa-auth-bff-and-service-auth.md)) |
| Database per service | БД на сервис | Each service owns its database; another service's database cannot be reached |
| Cache-aside | — | Read the cache first; on a miss, read the database and put the value in the cache. On a write, the classic variant deletes the key; Basket updates it instead: it commits to PostgreSQL, then writes the new value to Redis |
| Snapshot | снимок | A copy of data at the moment of an event, for example the product name and price in an order |
| Contract-first | — | The contract (OpenAPI, event schema) is written before the code |
| Contract test | контрактный тест | A test that checks that a service matches its contract |
| FR / NFR | функциональное / нефункциональное требование | Functional / non-functional requirement |
| Walking skeleton | — | A minimal end-to-end slice of the system that goes through all layers |

## Events and consistency

| Term | Russian | Meaning |
|------|---------|---------|
| Event | событие | A fact in the past tense that has already happened (`reservation.created`) |
| Outbox | — | Writing an event in the same database transaction as the data change, with publishing to the broker afterwards |
| Idempotency | идемпотентность | Running an operation again gives the same result as running it once |
| At-least-once | хотя бы один раз | A "at least once" delivery guarantee: duplicates are possible |
| Consumer group | группа потребителей | A group of Kafka consumers that share the partitions of a topic |
| Partition | партиция | An ordered part of a Kafka topic; order is guaranteed only inside it |
| DLQ | — | Dead-letter queue — a topic for messages that could not be processed after retries |
| Saga | сага | A business process made of local transactions in several services, where consistency is reached by compensations, not by a distributed transaction ([07-order-saga.md](07-order-saga.md)) |
| Choreography | хореография | A saga where services react to each other's events without a coordinator |
| Orchestration | оркестрация | A saga where a coordinator (a state machine) drives the steps |
| Compensation | компенсация | An action that undoes the effect of a completed saga step |
| Command | команда | A request to a specific service to perform an action; unlike an event it can be refused, and the sender waits for a reply. In the saga, the orchestrator's messages to the `*.commands.v1` topics ([06](06-api-and-event-conventions.md), ADR-0022) |
| Reservation | резерв | Stock set aside for a specific order: no longer available to other orders, but returned on cancellation (FR-INV-02) |
| Saga deadline | дедлайн саги | The time after which an unfinished order is cancelled by its owner (Order), even if the reply from another service never arrived (FR-ORD-07) |
| Eventual consistency | согласованность в конечном счёте | Data in different services becomes consistent not at once, but after some time |

## Security

| Term | Russian | Meaning |
|------|---------|---------|
| OIDC / OAuth2 | — | Authentication and authorisation protocols |
| PKCE | — | An extension of the Authorization Code flow for public clients |
| JWT | — | A signed token with statements (claims) |
| JWKS | — | A set of public keys used to verify a JWT signature |
| Client Credentials | — | A service getting a token on its own behalf, without a user |
| CSRF | — | Forging a request on behalf of a user; protection is mandatory with cookie sessions |

## Operations and Kubernetes

| Term | Russian | Meaning |
|------|---------|---------|
| Pod | под | The smallest unit that runs in Kubernetes, usually one container |
| Node | нода, узел | A machine (VM) the pods run on; we pay for it in the cloud |
| Control plane | — | The "brain" of Kubernetes (API, scheduler). In AKS it is managed by Azure and is free on the Free tier |
| AKS | — | Azure Kubernetes Service — Microsoft's managed Kubernetes |
| Ingress | входная точка | The cluster's entry point: an external load balancer for HTTP traffic. As a Kubernetes resource (`Ingress`) it is frozen; the project uses its successor, the Gateway API (ADR-0021) |
| Gateway API | — | The successor of `Ingress`: `GatewayClass` (which controller), `Gateway` (an entry point instance, listeners), `HTTPRoute` (host/path rules → Service). Not to be confused with the Gateway (YARP, ADR-0004) |
| Envoy Gateway | — | A Gateway API controller based on the Envoy proxy; it implements the entry point of the local cluster (ADR-0021) |
| HPA | — | Horizontal Pod Autoscaler — changes the number of pods automatically by load |
| Probe (liveness / readiness) | проба | Checks Kubernetes uses to decide whether to restart a pod or to send traffic to it |
| Kustomize | — | Building Kubernetes manifests without templates: a shared `base` + an `overlay` per environment that patches the base and adds its own parts (ADR-0020) |
| Overlay | — | A Kustomize layer for a specific environment (`overlays/local`, later `overlays/azure`): secrets, resources, HPA, the entry point on top of the shared `base` |
| PVC | — | PersistentVolumeClaim — a pod's request for a persistent volume; the data survives a pod restart |
| Job | — | A Kubernetes resource for a one-off task that runs until it succeeds; in the project, migrations and seed |
| Requests / limits | — | `requests` — how much CPU/memory the scheduler reserves for a container (and the base for the HPA %); `limits` — the ceiling; when memory goes over it, the container is killed (OOMKilled) |
| Rolling update | — | Updating a Deployment by replacing pods gradually: a new one passes readiness before the old one is removed, traffic is not interrupted |
| metrics-server | — | A cluster component that collects the CPU/memory of pods for `kubectl top` and HPA |
| k6 | — | A load testing tool (scenarios in JavaScript); in the project it runs distributed inside the cluster |
| Teardown | — | Deleting all created cloud resources after a session |
| Bicep | — | A language for describing Azure infrastructure as code |
| YARP | — | Yet Another Reverse Proxy — a .NET library for a gateway |

## Observability and tests

| Term | Russian | Meaning |
|------|---------|---------|
| OTel | — | OpenTelemetry — the standard for traces, metrics and logs |
| OTLP | — | The OpenTelemetry protocol for sending telemetry |
| Trace / traceId | трейс | The end-to-end chain of operations of one request and its identifier |
| Span | спан | One named segment of a trace (for example, one HTTP call or one publish to Kafka); a span has a parent, except the root one |
| RED | — | The Rate, Errors, Duration metrics |
| Circuit breaker | предохранитель | A fuse on an outgoing call: after a series of failures it "opens" for a while and returns an error/degradation at once, without waiting for new timeouts of the dependency |
| Testcontainers | — | A library that starts real databases and brokers in containers inside tests |
| Seed | начальные данные | The initial test data loaded by a script |

## Common words in these documents

| English | Russian |
|---------|---------|
| basket | корзина |
| order | заказ |
| checkout | оформление заказа |
| stock | остаток (на складе) |
| customer | покупатель |
| refund / charge | возврат / списание |
| retry | повтор |
| backlog | список отложенного |
| exit criteria | критерии выхода (из фазы) |
| trade-off | компромисс |
