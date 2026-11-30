# 08. UI for checking the system by hand (phase 6.1)

Status: Draft · Updated: 2026-10-04

## Why

After phase 6 the backend can do everything a customer and an administrator need: the basket, checkout, the saga with the reservation and the payment, cancellation and refund. But the SPA has only the catalog, the product card and the product admin (FR-WEB-01 is closed only partly), and the E2E for the basket, the order and the saga call the API directly. Right now you cannot walk through a scenario by hand and see what happens in the system meanwhile.

The goal of phase 6.1 is **checking MicroMart by hand in the browser**: a customer fills a basket, places an order and sees the status change through the saga; an administrator sees the orders, the saga state, the reservation and the payment, completes an order, sets stock and switches the behaviour of the fake payment provider. Every scenario from [07-order-saga.md](07-order-saga.md#scenarios-and-final-state) is reproduced by hand, and you can follow it in the telemetry (Aspire Dashboard, [ADR-0019](adr/0019-local-telemetry-backend.md)).

The phase closes the FR-WEB-01 debt and introduces no new technologies: the same SPA stack ([ADR-0018](adr/0018-frontend-stack.md)), the same services. There are two backend changes: admin access to orders in Order (FR-ORD-08) and a batch stock read in Inventory (`listStock`) — the second was added after the phase review (PR-0098), when one read per row of the product admin used up the Gateway request limit.

## Rules from a DDD point of view

The SPA is a client, not a bounded context. Hence four rules:

1. **No domain logic in the UI.** Statuses, cancellation reasons and allowed transitions come from the server. The UI may hide the "Cancel" button for `Completed`, but this is a hint, not a rule: Order still answers `409 order.status.invalid_transition`, and the UI shows this error as is.
2. **One language.** The screen uses the domain terms: `Created`, `Confirmed`, `Paid`, `Completed`, `Cancelled` and the reasons `OutOfStock`, `PaymentFailed`, `Timeout`, `CustomerRequest` ([glossary](glossary.md)). A human-readable label is allowed next to them, but not instead of them: the same word is searched for in logs and traces.
3. **The UI does not glue together other contexts' data for the customer.** The basket already comes with names and prices from Catalog (`BasketItem`, FR-BSK-05), the order keeps its own snapshot of the items ([ADR-0013](adr/0013-cross-service-data.md)). Customer pages do not go to Catalog for basket or order data. The exception is the admin order page: it deliberately shows the data of three contexts side by side (the order and the saga — Order, the reservation — Inventory, the payment — Payment), each from its own API, computing nothing from their combination. It is an operator tool, not a model.
4. **Payment simulation is not part of the domain.** The customer does not click "Pay": payment is a saga step that starts by itself after the reservation. The fake provider is an infrastructure adapter of Payment; its switch (`/fake-provider`, only in local environments, FR-PAY-01) lives on a separate "Dev tools" page and disappears if the API answers `404`. A "Pay" button with a choice of outcome on the order page would mix a test tool with the domain and would need a new status and a new saga step — the owner's decision (2026-10-03): we do not change the domain.

## Pages

| Route | Who | What it does | API | Requirement |
|-------|-----|--------------|-----|-------------|
| `/products/:id` | customer | the "Add to basket" button with a quantity; a guest sees a prompt to sign in | `addBasketItem` | FR-BSK-01, FR-WEB-01 |
| header | customer | the "Basket (N)" and "My orders" links | `getBasket` | FR-WEB-01 |
| `/basket` | customer | the items with their current price, changing the quantity, removing, emptying; an unavailable product is marked "No longer available", checkout is blocked; "Place order" | `getBasket`, `setBasketItemQuantity`, `removeBasketItem`, `clearBasket`, `createOrder` | FR-BSK-01/05, FR-ORD-01/04 |
| `/orders` | customer | their own orders, newest first, with pagination | `listOrders` | FR-ORD-03 |
| `/orders/:id` | customer | the status and the cancellation reason, the snapshot of the items, the total; "Cancel order" in `Created`/`Confirmed`/`Paid`; the status refreshes by itself while the saga runs | `getOrderById`, `cancelOrder` | FR-ORD-02/06 |
| `/admin/orders` | admin | all orders with a filter by status | `listOrders` (`scope=all`, `status`) | FR-ORD-08, FR-WEB-04 |
| `/admin/orders/:id` | admin | the order + the saga state (`state`, `releasePending`, `refundPending`) + the reservation + the payment; "Complete" (`Paid`), "Cancel" | `getOrderById`, `getOrderSaga`, `getReservation`, `getPayment`, `completeOrder`, `cancelOrder` | FR-ORD-05/06, FR-WEB-04 |
| `/admin/products` | admin | in the product list — the stock in the warehouse and changing it | `listStock`, `setStock` | FR-INV-01, FR-WEB-05 |
| `/admin/dev-tools` | admin, local only | the fake provider mode (`Succeed`/`Decline`/`Timeout`/`Random`, `failureRate`); the menu link is hidden if `GET /fake-provider` answers `404` | `getFakeProviderSettings`, `setFakeProviderSettings` | FR-PAY-01, FR-WEB-06 |

No new routes are needed in the Gateway: all paths are already proxied (`/api/v1/basket`, `/orders`, `/stock`, `/reservations`, `/payments`, `/fake-provider`). The client types are generated from the contracts `docs/api/*.openapi.yaml` by the same `openapi-typescript` as for the catalog (ADR-0018).

### Missing data is not an error

On the admin order page a `404` for the reservation or the payment is a normal state: the order has not reached that step yet, was rejected for lack of stock, or was cancelled before the charge. A `404` for a product's stock means "stock not set" (Inventory has no implicit zero). The UI shows this as an empty value with an explanation, not as a failure.

The stock in the product admin is read with **one request per page** — `GET /stock?productId=…&productId=…` (`listStock`, up to 100 ids, [06, "Batch read by id"](06-api-and-event-conventions.md#rest)); a product without stock is simply absent from the response, and that means "not set". At first (PR-0095) there was one read per row — up to 20 per page view, and the decision "acceptable for an operator tool" did not take the Gateway limit into account (100 requests per 10 s per IP, NFR-SEC-03): a page opened twice within a few seconds, together with the header requests, sent the rest of the UI into `429`. A full E2E run on the cluster during the phase review found this, fixed in PR-0098. The read is not repeated when the window gets focus back or on a `4xx`; saving the stock updates the cached pages with this product and cancels a read started before it, otherwise that read would bring back the old value. The fake provider mode on the Dev tools page is shown from Payment's answer, not from the last save: the setting lives in the memory of payment-api and is changed from another tab or reset by a restart.

## Checkout and idempotency

`POST /orders` has no body — the input is the basket. The UI keeps one `Idempotency-Key` per **checkout attempt** (FR-ORD-04):

- the key is a UUID v4 from `crypto.getRandomValues`, not `crypto.randomUUID()`: the browser gives the latter only in a secure context (HTTPS or `localhost`), and the local cluster is opened as `http://micromart.local` — it is not there (found live, PR-0093);
- the key lives until Order gives an **unambiguous** answer: `2xx` or `4xx`, except `408`/`429`. A network error, a timeout (15 s), `5xx` and an empty `2xx` keep the key — the order may have been created, and a repeat with the same key returns it instead of creating a second one; network errors and `5xx` are retried automatically twice;
- the key is stored outside the component: a created order empties the basket, and the checkout button disappears from the markup while a repeat may still be running;
- any change to the basket starts a new attempt — otherwise a repeat would return the order for the earlier content of the basket.

The button is disabled during the request ("Placing order…"). After `201` the UI resets the basket cache and goes to `/orders/:id`. An unambiguous refusal (`422 order.basket.empty`, `order.item.unavailable`) is shown with the text from the ProblemDetails; an ambiguous one as "the order may have been placed, check My orders", not as "error".

## Asynchronous statuses: polling

The order status is changed by the saga without the browser. The UI learns about it by polling (TanStack Query `refetchInterval`, 2 s):

- the customer order page — while the status is `Created` or `Confirmed`; `Paid` waits for the administrator and does not keep the polling going;
- the admin order page — while the saga state is not final (`Completed`, `Rejected`, `Compensated`). One rule for all four reads of the page (the order, the saga, the reservation, the payment): an order without a saga (`404`, closed before the orchestrator was introduced) is polled by the order status, as for the customer; a `4xx` on the saga read (the session expired, no permission) stops the polling — a repeat will not fix it; a `5xx` or a saga not read yet — the polling continues. The reads run on their own timers, so when the polling stops the page reads everything once more — otherwise a two-second-old `Reserved` reservation could stay next to `Compensated` (PR-0094).

A failed repeated poll does not remove the data already shown: an error replaces a section only if it has never been read yet.

We do not do push (SSE/WebSocket): it is a new technology and a new channel through the Gateway for the sake of a learning environment, and polling every 2 s on one open tab creates no load.

## Contract change: the admin order list (FR-ORD-08)

Right now `GET /orders` returns only the caller's orders. An administrator needs a list of all orders to find a `Paid` one and complete it, or to open a stuck saga. The change to `order.openapi.yaml` (the contract before the code, step 2 of the phase):

- `GET /orders?scope=all` — all orders, only for the `admin` role (a customer gets `403`); without `scope` or with `scope=mine` — as now;
- `status` — an optional filter by `OrderStatus`, available to both;
- the sorting and pagination are the same;
- `GET /orders/{id}` — an administrator reads any order (right now another user's order gives `404` to the admin too, although `cancelOrder` is already allowed for the admin); no change for the customer.

The alternative is a separate path `GET /admin/orders`. Rejected: in the Gateway it would fall into the Catalog catch-all route, and a new route would be needed for the same resource.

## Manual check scenarios

The same set as in the [saga scenario table](07-order-saga.md#scenarios-and-final-state), but through the browser. The preparation is in Dev tools and in the product admin. The saga commands go through `inventory.commands.v1`/`payments.commands.v1`, the replies through `inventory.reservation.v1`/`payments.payment.v1` ([07, "Commands and replies"](07-order-saga.md#commands-and-replies)).

| Scenario | Preparation (admin) | Action (customer) | Expected in the UI | What to look at in the telemetry |
|----------|---------------------|-------------------|--------------------|----------------------------------|
| Success | the `Succeed` mode, stock ≥ quantity | place the order | `Created` → `Confirmed` → `Paid`; admin "Complete" → `Completed`, the saga `Completed` | the trace `POST /api/v1/orders`; then one trace per saga step — the root `<topic> publish` (the sender's outbox relay), inside it the receiver's child `<topic> process` (see below) |
| Not enough stock | stock < quantity | place the order | `Cancelled (OutOfStock)`, the saga `Rejected`, no reservation | `reservation.rejected` |
| Payment declined | the `Decline` mode | place the order | `Cancelled (PaymentFailed)`, the reservation `Released`, the payment `Failed` | `payment.failed`, then `release-reservation` |
| Provider timeout | the `Timeout` mode | place the order | after ~30 s `Cancelled (PaymentFailed)`, the payment `Failed (ProviderTimeout)`, the reservation `Released`, the saga `Compensated` | the trace `payments.commands.v1 publish` lasts ~30 s — the Polly attempts |
| Cancellation before payment | the `Timeout` mode | cancel while the order is `Confirmed` (a window of ~30 s: 4 attempts of 5 s plus the Polly backoff) | `Cancelled (CustomerRequest)`, the reservation `Released`; while the charge is in progress — "No payment yet", the saga `Compensating` waiting for `payment.refunded`; after it — the payment `Failed (ProviderTimeout)`, the refund answered `NothingToRefund`, the saga `Compensated` ([07](07-order-saga.md#scenarios-and-final-state)) | a race between the compensation and the forward step ([07, "Races"](07-order-saga.md#races)) |
| Cancellation after payment | the `Succeed` mode | wait for `Paid`, "Cancel" | `Cancelled (CustomerRequest)`, the payment `Refunded`, the reservation `Released` | `refund-payment` and `release-reservation` |
| Saga deadline | stop `payment-api`; for convenience `Order__Saga__Timeout` shorter than 5 min | place the order | after the timeout — `Cancelled (Timeout)`, the saga `Compensating` with `refundPending`; after the service starts — `Compensated` | the `SagaDeadlineService` log, `releasePending`/`refundPending` |

**How the saga traces work** (checked live and against the code, PR-0098). `traceparent` goes in the Kafka message header, and the consumer opens the span `<topic> process` as a **child** of `<topic> publish` — it is one tree, not two traces with a reference (a span link). A new trace starts at each saga step: the message is sent by the outbox relay on a timer, outside the context of the HTTP request or of the processing of the previous message. That is why `POST /api/v1/orders` is a separate trace, and after that each command and each reply is its own trace with the root `<topic> publish`. In the Traces list the name filter searches only the roots: search for `publish`, not `process`.

A step-by-step guide with the addresses (SPA, Aspire Dashboard, Keycloak) and the users is the runbook `docs/runbooks/manual-walkthrough.md` (the last step of the phase).

## Testing

- Components and hooks — Vitest + Testing Library + MSW, as in phases 1–2 (NFR-TST-01, coverage from 80%).
- E2E through the browser (Playwright, NFR-TST-02): basket → checkout → `Paid` → admin "Complete" → `Completed`; and cancellation by the customer after payment. The existing API-level `basket.spec.ts`, `checkout.spec.ts`, `saga.spec.ts` stay: they check all branches of the saga faster and more reliably than through the UI.
- Order: tests for `scope=all`/`status` (unit + integration, `403` for a customer).
- Inventory: tests for `listStock` (unit, a repository integration test, API: `401`/`403`, only products with stock, repeats, the limit of 100 distinct ids, `400` with `errors.productId`).
- The Gateway limit in the E2E: the suite runs in one thread from one IP, and the limit (100 requests per 10 s) is designed for one live user and is not raised for the tests. A spec that runs after a dense one (sign-ins and full page loads within seconds, 3–5 header requests per load), or is dense itself, starts with a fresh window — `waitForFreshRateLimitWindow()` in `e2e/support/bff.ts` (PR-0098).

## Out of scope for the phase

- Push updates of statuses (SSE/WebSocket).
- A "Pay" button and any changes to the saga.
- The guest basket (FR-BSK-06), search, reviews.
- A redesign: the visual style is the same as the existing pages.
