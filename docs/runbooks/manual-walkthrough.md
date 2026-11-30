# Checking MicroMart by hand in the browser (phase 6.1)

Status: Draft · Updated: 2026-10-04

A step-by-step run of the saga scenarios from [08-ui-for-manual-testing.md](../08-ui-for-manual-testing.md#manual-check-scenarios) on the local cluster: what to click, what should happen in the UI and where to see it in the telemetry. For learning: each scenario is a reason to open a trace and see how an order goes through Order, Inventory and Payment over Kafka.

Fully walked through on 2026-10-04 (PR-0098, at the phase 6.1 close): all seven scenarios in the browser, the traces of each found in Aspire Dashboard; the expected results below are written from that run.

## Preparation

1. The cluster is up: `deploy/k8s/deploy-local.sh` (Docker Desktop Kubernetes, the `docker-desktop` context). Local only, no costs. If only `web` changed, rebuilding its image is enough:

   ```bash
   docker build -f web/Dockerfile -t localhost:5000/micromart/web:local . && docker push localhost:5000/micromart/web:local
   kubectl -n micromart rollout restart deployment/web
   ```

2. In `hosts`: `127.0.0.1 micromart.local keycloak.micromart.local`.
3. Aspire Dashboard (telemetry, [ADR-0019](../adr/0019-local-telemetry-backend.md)) — in a separate terminal:

   ```bash
   kubectl -n micromart port-forward svc/aspire-dashboard 18888:18888
   ```

   and open `http://localhost:18888` (no sign-in locally).
4. Two browser windows (a normal one and an incognito one — different BFF sessions):

   | Window | User | Password | What for |
   |--------|------|----------|----------|
   | admin | `admin1` | `admin1-dev-only` | stock, Dev tools, "All orders", completion |
   | customer | `customer1` | `customer1-dev-only` | basket, checkout, "My orders", cancellation |

   The passwords are for local environments only (the realm `deploy/compose/keycloak/micromart-realm.json`).

5. **Warm-up after pods restart.** After a restart the Kafka consumers pick up the topics only when the metadata refreshes (up to 5 minutes, PR-0093, backlog). If the saga "stands still" in `Created`/`Confirmed` right after a deployment, wait instead of looking for a bug; the first order after a restart is best placed in the "Success" scenario.

## How to look at the telemetry

- **Traces:** checkout is the trace `POST /api/v1/orders/{**catch-all}` (Gateway → Order). After that **each saga step is its own trace** with the root `<topic> publish` in the sender (the outbox relay sends it on a timer, outside the request context), and the receiver's span `<topic> process` with the queries to its database is **inside** that trace, as a child (`traceparent` in the Kafka header), not a separate trace. The Traces list filter searches only by roots: type `publish` (or the topic name); `process` finds nothing. The order's chain in time: `inventory.commands.v1 publish` (reserve) → `inventory.reservation.v1 publish` (reply) → `payments.commands.v1 publish` (charge) → `payments.payment.v1 publish` (reply) and so on ([07, "Commands and replies"](../07-order-saga.md#commands-and-replies)). The trace duration is the time until the receiver finishes processing: for charge in the `Timeout` mode this is ~30 s of Polly attempts.
- **Structured logs:** filter by resource and level; the `traceId` from an error's ProblemDetails in the UI is searched here too.
- **The admin order page** (`/admin/orders/:id`) shows the same from the other side: the order, the saga state (`state`, `releasePending`, `refundPending`), the reservation and the payment; it refreshes by itself until the saga is final.

## Scenarios

Before each scenario (admin window): **Admin** → the product row → "New stock" → **Set**; **Dev tools** → the mode → **Save**, the line "In effect: …" confirms the mode. Customer: the product card → **Add to basket** → **Basket (N)** → **Place order** → the order page.

| # | Scenario | Preparation (admin) | Action (customer) | Expected in the UI | In the telemetry |
|---|----------|---------------------|-------------------|--------------------|------------------|
| 1 | Success | stock ≥ quantity, `Succeed` | place the order | `Created` → `Confirmed` → `Paid` by themselves; admin: **All orders** → filter `Paid` → the order → **Complete order** → the order and the saga are `Completed` | `POST /orders`; `reserve-stock` → `reservation.created`, `charge-payment` → `payment.succeeded` |
| 2 | Not enough stock | stock less than the quantity (for example, 1 for a quantity of 2) | place the order | `Cancelled (OutOfStock)`; admin: the saga is `Rejected`, "No reservation", "No payment" | `reservation.rejected` in `inventory.reservation.v1`; `charge-payment` was not sent, no compensations |
| 3 | Payment declined | `Decline` | place the order | `Cancelled (PaymentFailed)`; admin: the payment is `Failed (Declined)`, the reservation `Released`, the saga `Compensated` | `payment.failed`, then `release-reservation` → `reservation.released` |
| 4 | Provider timeout | `Timeout` | place the order | after ~30 s `Cancelled (PaymentFailed)`; admin: the payment is `Failed (ProviderTimeout)`, the reservation `Released`, the saga `Compensated` | the trace `payments.commands.v1 publish` lasts ~30 s — the Polly attempts (4 of 5 s with backoff); then `payment.failed` and `release-reservation` |
| 5 | Cancellation before payment | `Timeout` | place the order and within ~30 s, while it is `Confirmed`, click **Cancel order** | `Cancelled (CustomerRequest)`; the reservation `Released`. While the charge is in progress: the saga is `Compensating` ("payment.refunded not received yet"), the payment "No payment yet" — Payment saves the payment only after the provider answers. After ~15–30 s: the payment is `Failed (ProviderTimeout)`, the saga `Compensated` | a race between the compensation and the forward step ([07, "Races"](../07-order-saga.md#races)): the `refund-payment` trace lasts while it waits behind the charge in the same partition; the reply `payment.refunded` with the `outcome` `NothingToRefund` |
| 6 | Cancellation after payment | `Succeed` | wait for `Paid`, **Cancel order** | `Cancelled (CustomerRequest)`; admin: the payment is `Refunded`, the reservation `Released`, the saga `Compensated` | `refund-payment` and `release-reservation`, the replies `payment.refunded`/`reservation.released` |
| 7 | Saga deadline | see below | place the order | after the timeout `Cancelled (Timeout)`; the saga is `Compensating` with "payment.refunded not received yet", the reservation `Released`; after payment-api starts — the saga `Compensated`, the payment `Refunded` | Structured logs of `order-api`: "Saga deadline cancelled … overdue order(s)", then the race and the warning about a long-running compensation (see below) |

After scenarios 3–5 set **Dev tools** back to `Succeed` — otherwise the next order will not be paid either.

### Scenario 7: the saga deadline

It changes the deployment (local cluster only); by default the deadline is 5 minutes, and overdue orders are searched for every 15 s.

```bash
# a shorter deadline, so as not to wait 5 minutes (restarts order-api)
kubectl -n micromart set env deployment/order-api Order__Saga__Timeout=00:01:00
kubectl -n micromart rollout status deployment/order-api
# Payment is unavailable: charge-payment piles up in Kafka
kubectl -n micromart scale deployment/payment-api --replicas=0
```

Place an order (there is stock). After 60–75 s (the deadline plus up to 15 s until the next search): `Cancelled (Timeout)`, the reservation `Released`, the saga `Compensating` with "refund-payment sent, payment.refunded not received yet" — there is no reply to `refund-payment`, Payment is off. Then:

```bash
kubectl -n micromart scale deployment/payment-api --replicas=1
# restore the default deadline
kubectl -n micromart set env deployment/order-api Order__Saga__Timeout-
```

Payment processes the queued commands in order: `charge-payment` for the already cancelled order (the charge goes through) and `refund-payment` (the refund); the saga becomes `Compensated`, the payment `Refunded`, the "not received yet" mark disappears. The Structured logs of `order-api` (filter `saga`) show the whole history: "Saga deadline cancelled {Count} overdue order(s) (FR-ORD-07)"; "{EventType} for order {OrderId} ignored: saga is {SagaState} (docs/07 races)" — a late `payment.succeeded` for a compensating saga; the Warning "Saga of order … still compensating (release pending…, refund pending…)" — the detector of long-running compensations while Payment was off (the placeholder values are in the entry details). Restarting payment-api resets the fake provider mode to the value from the configuration — check it on **Dev tools**. Allow for the consumer warm-up after a restart ("Preparation" section, item 5).

## If something is wrong

| Symptom | Where to look |
|---------|---------------|
| An order stays long in `Created`/`Confirmed` right after a deployment | the Kafka consumer warm-up (preparation item 5); the logs of `order-api`, `inventory-api`, `payment-api` — `Unknown topic or partition` |
| An error in the UI with the text "Something went wrong" | `5xx`: the `traceId` from the response (the Network tab) → Structured logs |
| `429` | the Gateway rate limit (100 requests per 10 s per IP; both browser windows are one IP; each full page load is 3–5 header requests, the admin order page polls 4 reads every 2 s) — wait 10 s |
| A window is suddenly signed out ("Log in to …", "Admin access required.") | the same user signed in/out somewhere else — for example, the E2E (`auth.spec.ts` signs `customer1` out); sign in again |
| No **Dev tools** link | the fake provider switch is off in this environment (`Payment__FakeProvider__AllowRuntimeOverride`) — this is how it should be outside local environments |
