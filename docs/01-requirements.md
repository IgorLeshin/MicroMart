# 01. Requirements

Status: Draft · Updated: 2026-12-01

Priorities: **M** — must (needed within its phase), **S** — should, **C** — could. The "Phase" column refers to [02-roadmap.md](02-roadmap.md).

## Actors

- **Guest** — browses the catalog.
- **Customer** — a registered user: basket, orders.
- **Administrator** — manages the catalog and the warehouse.

## Functional requirements

### Catalog

| ID | Requirement | Pr. | Phase |
|----|-------------|-----|-------|
| FR-CAT-01 | A product list with pagination and a filter by category | M | 1 |
| FR-CAT-02 | A product card (name, description, price, image, category) | M | 1 |
| FR-CAT-03 | An administrator creates, changes and hides products | M | 2 |
| FR-CAT-04 | Full-text search over products | C | 8 |
| FR-CAT-05 | The initial catalog data is loaded by a seed script (idempotent, dev environment only) | M | 1 |
| FR-CAT-06 | Batch lookup of products by a list of IDs (name, price, availability) for Basket and Order | M | 3 |

### Basket

| ID | Requirement | Pr. | Phase |
|----|-------------|-----|-------|
| FR-BSK-01 | A customer adds products to the basket, changes their quantity and removes them. The basket belongs to the user (`userId`) and is available from any device (browser, mobile app) | M | 2 |
| FR-BSK-02 | The basket is stored for a long time in PostgreSQL (the source of truth; the period is configurable, 90 days since the last change by default). Redis is used as a read cache (cache-aside) | M | 2 |
| FR-BSK-03 | Prices in the basket are taken from the catalog at the moment of checkout, not at the moment of adding | S | 3 |
| FR-BSK-04 | At checkout the basket turns into a snapshot in the Order service and is emptied; the order does not depend on what happens to the basket later | M | 3 |
| FR-BSK-05 | When the basket is opened, the prices and availability of the products are re-checked against the catalog; the user sees "price changed" or "product no longer available" | S | 3 |
| FR-BSK-06 | A guest basket (without signing in) is stored in Redis with a short TTL and merged with the user's basket on sign-in | C | backlog |

### Orders

| ID | Requirement | Pr. | Phase |
|----|-------------|-----|-------|
| FR-ORD-01 | Checkout from the basket | M | 3 |
| FR-ORD-02 | Order statuses: `Created` → `Confirmed` (the stock reservation is received) → `Paid` → `Completed`; `Cancelled` is possible before `Completed` (with a reason: `OutOfStock`, `PaymentFailed`, `Timeout`, `CustomerRequest`). The transitions are the saga, [07-order-saga.md](07-order-saga.md); before phase 6 the order stays in `Created` | M | 3 (fully 6) |
| FR-ORD-03 | The customer's order history | M | 3 |
| FR-ORD-04 | Resending an order creation request does not create a duplicate (the `Idempotency-Key` header), also when the service crashes between the steps of the request or when two requests with the same key run at the same time. A key belongs to the user who sent it: the same key from another user is a different key (FR-IDN-03) | M | 3 |
| FR-ORD-05 | An administrator moves a paid order to `Completed` (delivery is not modelled) | M | 6 |
| FR-ORD-06 | A customer cancels their own order in the `Created`, `Confirmed` or `Paid` status (an administrator — any order); the reservation is released, a paid order is refunded (FR-PAY-02). Cancelling a `Completed` order is `409`; cancelling an already cancelled order again gives no error and no repeated compensation | M | 6 |
| FR-ORD-07 | An order does not hang in an intermediate status: an order in `Created`/`Confirmed` for longer than a configurable timeout (5 min by default) is cancelled with the reason `Timeout` and compensated | M | 6 |
| FR-ORD-08 | An administrator sees all orders (not only their own) with a filter by status and opens any order; a customer sees only their own, and the status filter is available to them too | M | 6.1 |

### Warehouse (Inventory)

| ID | Requirement | Pr. | Phase |
|----|-------------|-----|-------|
| FR-INV-01 | Stock is tracked by `productId`; an administrator sets the stock through the API | M | 3 |
| FR-INV-04 | On the `order.created` event the stock decreases (simplified, without reservations; a shortage is logged and does not block the order). A repeated delivery of the event does not change the stock. **Replaced in phase 6** by reservations (FR-INV-02/03) | M | 3 |
| FR-INV-02 | Reserving stock for an order and releasing the reservation on cancellation | M | 6 |
| FR-INV-03 | An order is not confirmed when there is not enough stock | M | 6 |

### Payment (stub)

| ID | Requirement | Pr. | Phase |
|----|-------------|-----|-------|
| FR-PAY-01 | A fake provider with configurable behaviour: success, decline, timeout, random failure. The default mode comes from an environment variable; switching on the fly is an admin endpoint that is enabled by a flag only in local environments | M | 6 |
| FR-PAY-02 | A refund when a paid order is cancelled | S | 6 |

### Notifications

| ID | Requirement | Pr. | Phase |
|----|-------------|-----|-------|
| FR-NTF-01 | Notifying the customer about an order status change (email in a sandbox, for example MailHog) | S | 8 |

### Users and access (Identity, Keycloak)

| ID | Requirement | Pr. | Phase |
|----|-------------|-----|-------|
| FR-IDN-01 | Sign-up and sign-in through OIDC (Authorization Code); for the SPA the Gateway as a BFF performs the sign-in, and the tokens cannot be reached by JavaScript ([ADR-0014](adr/0014-spa-auth-bff-and-service-auth.md)) | M | 2 |
| FR-IDN-02 | The `customer` and `admin` roles; access to operations is checked by role | M | 2 |
| FR-IDN-03 | A customer sees only their own basket and orders | M | 2 |

### Frontend (React SPA)

| ID | Requirement | Pr. | Phase |
|----|-------------|-----|-------|
| FR-WEB-01 | Pages: catalog, product card, basket, checkout, my orders (with the status and cancellation). The catalog and the card are phase 1; the rest did not make it into phases 2–3 (the E2E went through the API) and was moved to 6.1, [08-ui-for-manual-testing.md](08-ui-for-manual-testing.md) | M | 1, 6.1 |
| FR-WEB-02 | Sign-in and sign-out through Keycloak | M | 2 |
| FR-WEB-03 | An admin section for managing products | S | 2 |
| FR-WEB-04 | An admin section for orders: a list of all orders with a filter by status; an order page with the saga state, the reservation and the payment; completion and cancellation | M | 6.1 |
| FR-WEB-05 | An administrator sees and sets a product's stock in the warehouse (the UI for FR-INV-01) | M | 6.1 |
| FR-WEB-06 | A "Dev tools" page for switching the fake payment provider (FR-PAY-01); it is shown only if the switch is enabled on the Payment side (local environments) | M | 6.1 |

## Non-functional requirements

| ID | Category | Requirement | Phase |
|----|----------|-------------|-------|
| NFR-ARC-01 | Architecture | Each service has its own database; another service's database cannot be reached | 1 |
| NFR-ARC-02 | Architecture | The client talks only to the gateway; the services are not exposed outside | 1 |
| NFR-ARC-03 | Architecture | Events are published through a transactional outbox (no event is lost on a failure) | 3 |
| NFR-ARC-04 | Architecture | Event consumers are idempotent (at-least-once delivery) | 3 |
| NFR-OPS-01 | Operations | The whole system runs locally with one command (`docker compose up`) | 1 |
| NFR-OPS-02 | Operations | Every service has liveness/readiness health endpoints | 1 |
| NFR-OPS-03 | Operations | Configuration through environment variables, secrets not in git | 1 |
| NFR-OPS-04 | Operations | Every database migration is versioned and applied automatically | 1 |
| NFR-OBS-01 | Observability | Structured logs with a `traceId` | 4 |
| NFR-OBS-02 | Observability | OpenTelemetry traces across HTTP and Kafka; RED metrics per service | 4 |
| NFR-SEC-01 | Security | All protected endpoints require a valid JWT | 2 |
| NFR-SEC-02 | Security | Input validation at the boundary of every service | 1 |
| NFR-SEC-03 | Security | Rate limiting at the gateway | 2 |
| NFR-SEC-04 | Security | The services validate the token themselves (defense in depth) and authenticate each other's calls (ADR-0014) | 2 |
| NFR-SEC-05 | Security | Secrets are not stored in git. Dev credentials (for example, in the Keycloak realm) are allowed only with an explicit `dev-only` mark, are not used outside the local environment, and the values for other environments come from environment variables | 2 |
| NFR-SEC-06 | Security | Personal data (address, email) does not get into logs and traces | 4 |
| NFR-REL-01 | Reliability | Timeouts, retries with backoff and a circuit breaker on outgoing calls | 4 |
| NFR-REL-02 | Reliability | One service going down does not break the others (degradation, not a cascade) | 4 |
| NFR-REL-03 | Reliability | An unavailable cache (Redis) does not break the service: basket reads and writes go to PostgreSQL, a cache error counts as a miss and is logged as a warning. A request does not wait for the standard Redis client timeout (5 s): with a broken connection a cache call fails at once, with a hung Redis — in no more than 1 s. The exception is the first connection attempt if Redis is already unavailable when the service starts: once per process, about 2 s (measured on Windows). Acceptable: if a cache write failed, the basket view may be stale until the entry's TTL expires (10 min); basket changes always read PostgreSQL and are not affected | 6.1 |
| NFR-PERF-01 | Performance | The catalog list answers with p95 < 300 ms locally at 100 RPS | 5 |
| NFR-TST-01 | Testing | Coverage of at least 80%; unit, integration (Testcontainers), contract tests | 1+ |
| NFR-TST-02 | Testing | E2E (Playwright) for critical scenarios: catalog (ph. 1), sign-in and basket (ph. 2), checkout (ph. 3); basket → order → `Completed` and cancellation by the customer through the UI (ph. 6.1) | 1–3, 6.1 |
| NFR-CST-01 | Cost | Azure costs do not exceed the numeric budget approved by the owner and recorded in [05-cost-policy.md](05-cost-policy.md). Until the number is set, phase 7 does not start | 7 |

## Open questions

The list is kept in [03-architecture-overview.md](03-architecture-overview.md#open-decisions).
