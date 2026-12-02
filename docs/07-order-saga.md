# 07. Order saga

Status: Draft · Updated: 2026-10-04

How an order becomes consistent between Order, Inventory and Payment (phase 6, [ADR-0010](adr/0010-saga-later-choreography-first.md)). First **choreography** — this document describes it; then **orchestration** ([ADR-0022](adr/0022-saga-orchestration-approach.md): our own state machine in Order, commands through Kafka, replacing the choreography) and a written comparison at the end of the document.

Requirements: FR-ORD-02/05/06/07, FR-INV-02/03, FR-PAY-01/02. Event rules: [06-api-and-event-conventions.md](06-api-and-event-conventions.md).

## Scenarios and final state

The phase is closed when every scenario ends in a **consistent** state: the order status, the reservation and the payment do not contradict each other.

| Scenario | Order | Reservation (Inventory) | Payment (Payment) |
|----------|-------|-------------------------|-------------------|
| Success | `Paid` (→ `Completed` by an admin) | `Reserved` | `Succeeded` |
| Not enough stock | `Cancelled` (`OutOfStock`) | none (nothing was taken) | none |
| Payment declined | `Cancelled` (`PaymentFailed`) | `Released` | `Failed` |
| Payment provider timeout | `Cancelled` (`PaymentFailed`) | `Released` | `Failed` (`ProviderTimeout`) |
| Saga timeout (a service did not answer) | `Cancelled` (`Timeout`) | `Released` or none | none / `Refunded` |
| Cancellation by the customer before payment | `Cancelled` (`CustomerRequest`) | `Released` | none, or `Failed` if the charge was already in progress (see below) |
| Cancellation by the customer after payment | `Cancelled` (`CustomerRequest`) | `Released` | `Refunded` |

Check (step 7, PR-0084): `web/e2e/saga.spec.ts` runs on one environment the success (and the completion by an admin, after which a cancellation is `409`), cancellation by the customer after payment, payment declined, provider timeout and not enough stock, switching the fake provider on the fly. The saga timeout is not part of the E2E (5 minutes): the Order integration tests check it, and it passed live in PR-0082 and PR-0083. The E2E does not reproduce cancellation by the customer **before** payment: in the `Succeed` mode the payment finishes before the HTTP request arrives. This transition is covered by the Order tests.

The manual check in the browser (phase 6.1, PR-0098) passed all seven scenarios, including cancellation before payment and the saga timeout. Cancellation before payment could be reproduced only in the `Timeout` mode: `charge-payment` is already in Payment and goes through Polly attempts (~30 s) when the cancellation arrives. Then there **is** a payment — `Failed (ProviderTimeout)` — and `refund-payment` waits behind the charge in the same partition and answers `NothingToRefund` when it finishes; the saga becomes `Compensated` after that reply. The state is consistent (no money was taken), but "no payment" is true only for a cancellation before `charge-payment` reached Payment. While the charge is in progress, `getPayment` answers `404`: Payment saves the payment only after the provider answers.

## Choreography: event flow

There is no coordinator: each service reacts to other services' events and publishes its own through the transactional outbox (NFR-ARC-03). HTTP commands exist only at the entrance (checkout, cancellation, completion) — between services in the saga there are only events.

```mermaid
sequenceDiagram
    participant O as Order
    participant I as Inventory
    participant P as Payment
    O->>O: POST /orders → Created
    O-->>I: order.created
    alt enough stock
        I-->>O: reservation.created
        O->>O: Confirmed
        O-->>P: order.confirmed (amount)
        alt provider accepted
            P-->>O: payment.succeeded
            O->>O: Paid
        else provider declined / timed out
            P-->>O: payment.failed
            O->>O: Cancelled (PaymentFailed)
            O-->>I: order.cancelled → reservation released
        end
    else at least one item is short
        I-->>O: reservation.rejected
        O->>O: Cancelled (OutOfStock)
        O-->>I: order.cancelled (no reservation — no-op)
    end
```

## Topics and events

All message keys are `orderId` (the order of one order's events inside a topic). `correlationId` = `orderId` in all saga events; `causationId` = the `eventId` of the event that caused this one.

| Topic | Publisher | Event | `data` | Consumers |
|-------|-----------|-------|--------|-----------|
| `orders.order.v1` | Order | `order.created` (exists) | `orderId`, `userId`, `items[productId, quantity]` | Inventory: reservation |
| `orders.order.v1` | Order | `order.confirmed` | `orderId`, `userId`, `totalAmount` | Payment: charge |
| `orders.order.v1` | Order | `order.cancelled` | `orderId`, `reason` | Inventory: release the reservation; Payment: refund if paid |
| `inventory.reservation.v1` | Inventory | `reservation.created` | `orderId`, `items[productId, quantity]` | Order: → `Confirmed` |
| `inventory.reservation.v1` | Inventory | `reservation.rejected` | `orderId`, `shortages[productId, requested, available]` | Order: → `Cancelled` |
| `payments.payment.v1` | Payment | `payment.succeeded` | `orderId`, `paymentId`, `amount` | Order: → `Paid` |
| `payments.payment.v1` | Payment | `payment.failed` | `orderId`, `paymentId`, `reason` | Order: → `Cancelled` |

Not published (no consumer, YAGNI): `order.paid`, `order.completed`, `reservation.released`, `payment.refunded`. The refund and the release of the reservation are visible through the admin APIs of their services. If a consumer appears, the event is added without breaking anything (a new `eventType` in the same topic).

**An unknown `eventType` is skipped.** `orders.order.v1` now has three types, and every consumer sees all of them. A consumer dispatches by `eventType`, and a type it does not handle is acknowledged (commit offset) with no action. Before phase 6 this was not the case: `OrderCreatedEventParser` does not read `eventType`, and an `order.confirmed` with an `items` field would have taken the stock a second time. That is why dispatching is introduced **before** the first new type is published.

## Order: state machine

| From | Trigger | To | Publishes |
|------|---------|----|-----------|
| `Created` | `reservation.created` | `Confirmed` | `order.confirmed` |
| `Created` | `reservation.rejected` | `Cancelled` (`OutOfStock`) | `order.cancelled` |
| `Confirmed` | `payment.succeeded` | `Paid` | — |
| `Confirmed` | `payment.failed` | `Cancelled` (`PaymentFailed`) | `order.cancelled` |
| `Created`, `Confirmed` | the saga deadline (FR-ORD-07) | `Cancelled` (`Timeout`) | `order.cancelled` |
| `Created`, `Confirmed`, `Paid` | `POST /orders/{id}/cancel` (FR-ORD-06) | `Cancelled` (`CustomerRequest`) | `order.cancelled` |
| `Paid` | `POST /orders/{id}/complete`, admin (FR-ORD-05) | `Completed` | — |

- Every transition to `Cancelled` publishes `order.cancelled` — uniformly, even when there is nothing to compensate: the consumer itself knows whether it has anything to undo.
- An event that arrives for an order in an unsuitable status (for example, `payment.succeeded` after a cancellation by timeout) is **ignored** with a log entry and is not treated as an error: the other side will do the compensation (see the races below).
- An HTTP transition from a disallowed status is `409 Conflict` (ProblemDetails, `code: order.status.invalid_transition`). Repeating a transition that is already done (cancelling a `Cancelled` order, completing a `Completed` one) is `200` with the current state and without a new event: a client that repeated the request after a network failure must not get an error.
- `cancellationReason` is stored in the order and returned by the API (`OutOfStock`, `PaymentFailed`, `Timeout`, `CustomerRequest`).
- The transition and the outbox write are one transaction. The order row is protected by a concurrency token (`xmin`): the event consumer, the background deadline and the HTTP cancellation run in parallel in one process, and the loser re-reads the order and checks the status again.
- Implementation (step 5, PR-0082): all transitions go through one `OrderTransitionRunner`: deduplication by the `eventId` of the causing event → reading the order "for update" (the EF tracker is cleared so that a retry sees the winner's write) → the domain transition (`Applied`/`AlreadyInState`/`NotAllowed`) → one `SaveChanges`: the status, the event (only on `Applied`) and `processed_messages`. An `xmin` conflict → up to 3 attempts; after that an exception (the consumer retries the whole message, HTTP gives `500`). `xmin` is a PostgreSQL system column: the `AddColumn xmin` generated by EF was removed from the migration by hand (a known Npgsql behaviour when a token is added to an existing table).
- The Payment reply (step 7, PR-0084): Order subscribes to `payments.payment.v1` with the same `order-service` group; `payment.succeeded` → `Paid` without publishing, `payment.failed` → `Cancelled (PaymentFailed)` + `order.cancelled`. There is no order **between** topics, but it is not needed: `payment.*` appears only after `order.confirmed`, that is, after Order has already processed `reservation.created`; any late event is checked against the current status.
- An event about an order that does not exist in Order is marked as processed and ignored (a `Warning` log). The deadline takes at most 100 orders per pass (the index `(status, created_at)`), the rest go to the next pass.

## Inventory: reservations

- `Stock.Quantity` is the **available** stock (what can be reserved). `PUT /stock/{productId}` still sets it as an absolute value and does not touch reservations.
- `Reservation` (key `orderId`): the items and the status `Reserved` → `Released`.
- `order.created`: the reservation is **all or nothing** in one transaction. If at least one item is short (a product without a stock record too, its stock counts as 0), nothing changes and `reservation.rejected` is published (FR-INV-03). Otherwise the stock decreases, a `Reservation` is created, `reservation.created` is published (FR-INV-02).
- `order.cancelled`: if there is a `Reserved` reservation, the stock is returned and the status becomes `Released`. No reservation or already `Released` — a no-op.
- The reservation of a paid/completed order stays `Reserved`: delivery is not modelled (FR-ORD-05), the goods are considered gone.
- Concurrency: no unprotected "read → subtract → write". **Pessimistic row locking** is chosen — `SELECT … FROM stocks WHERE product_id = ANY(…) ORDER BY product_id FOR UPDATE` in the same transaction as the write (step 4, PR-0081). The first sketch — a conditional `UPDATE … WHERE quantity >= n` — was rejected: `reservation.rejected` must contain the **exact** `available` for each short item, and a conditional `UPDATE` says only "it did not work"; reading again after the rollback may already show other numbers. The lock keeps the values read correct until the commit; `ORDER BY product_id` is one locking order, so two orders with shared products do not deadlock. A concurrent `PUT /stock` waits for the commit and then overwrites the absolute value. Right now `orders.order.v1` has one partition (`num.partitions=1` is the broker default, checked live), and two reservations do not run in parallel, but the lock is needed because of `PUT /stock` and in case the number of partitions grows. The integration test "10 parallel orders for 5 units" fails without `FOR UPDATE` (more is sold than there is), and with it there are exactly 5 reservations.
- First an **advisory lock on the order** is taken (`pg_advisory_xact_lock` on the hash of `orderId`, until the commit), then the stock rows. Without it two events of one order with different `eventId`s (for example, when consumers overlap during a rebalance) read the same reservation status — the test "8 parallel cancellations" returned the units 8 times. Locking the `reservations` row does not work: before the first reservation there is no row. The locking order is the same everywhere (order → stock by `product_id`), there are no deadlocks.
- **A broken event** (no `eventId`/`orderId`/`items`, `Guid.Empty`, `quantity <= 0`, an overflowing sum) is not a business refusal but a publisher error: the handler throws an exception, after retries the message goes to the DLQ, `reservation.*` is not published. The order does not hang forever: the saga deadline cancels it (FR-ORD-07), and the incoming `order.cancelled` is a no-op for Inventory. An empty `eventId` is rejected explicitly: otherwise it would get into `processed_messages`, and all following messages without an id would silently count as duplicates.
- A repeated `order.created` for an order that already has a reservation publishes nothing: the first `reservation.created` is already in the outbox and will be delivered (at-least-once).
- The stock is protected in the database too: `CHECK (quantity >= 0)` on `stocks`, `CHECK (quantity > 0)` on `reservation_items`; returning a reservation is a `checked` addition (an admin could have set the stock near `int.MaxValue`).
- `inventory-api` has **exactly 1 replica, no HPA** (the owner's decision, step 4): it now has the same outbox relay as `order-api`, and the same rule (docs/04 "HPA").
- FR-INV-04 (the unconditional decrease) is replaced by this logic.

## Payment: fake provider and refunds

- A new service following [ADR-0017](adr/0017-service-structure-and-dotnet-stack.md), with its own database `postgres-payment`. `Payment` (unique by `orderId`): the amount, the status `Succeeded` / `Failed` / `Refunded`, the decline reason.
- `order.confirmed` → a call to the provider → `payment.succeeded` or `payment.failed`. A repeated event for the same `orderId` does not charge a second time (uniqueness + `processed_messages`).
- `order.cancelled` → if the payment is `Succeeded`, a refund call to the provider, the status `Refunded` (FR-PAY-02); otherwise a no-op.
- **The fake provider (FR-PAY-01)** is an in-process implementation of `IPaymentProvider`, with the modes: `Succeed`, `Decline`, `Timeout` (the answer takes longer than the Polly timeout), `Random` (a transient error with the probability `FailureRate`; Polly retries, so some of these cases still end in success).
  - The default mode is the environment variable `Payment__FakeProvider__Mode`.
  - Switching on the fly is `PUT /fake-provider` (only `admin`), enabled by the flag `Payment__FakeProvider__AllowRuntimeOverride=true` (only `overlays/local` and compose); by default the endpoint answers `404`. It is needed for the E2E, to run all scenarios on one environment without restarts.
  - The call is wrapped in Polly (timeout + retries, with the same parameters as the phase 4 HTTP calls). When the retries run out → `payment.failed` with `reason: ProviderTimeout` / `ProviderError`.
  - **A simplification:** with a real provider a timeout is an *unknown* outcome (the money may have been taken), and it is resolved by a status request by the idempotency key. The fake guarantees that on a timeout nothing was charged, so we treat the payment as failed at once. With a real provider this simplification would be a defect: a `Failed (ProviderTimeout)` payment is not refunded on cancellation (`NeedsRefund` is only for `Succeeded`), while the money may have gone — a status check is needed before writing the outcome.
- `GET /payments/{orderId}` (only `admin`) shows the payment; the E2E checks the refund through it.
- Implementation (step 6):
  - **The provider call is outside the database transaction.** A charge with Polly retries lasts up to ~35 s (the `Timeout` mode: 4 attempts of 5 s + backoff); there is no reason to keep a transaction and a pooled connection open all that time. The order: check `processed_messages` and whether a payment exists for the `orderId` → call the provider → one `SaveChanges` (the payment, the event in the outbox, `processed_messages`). Two parallel processings of one order hit the unique index `order_id`; the loser fails, the consumer retries the message and sees that the payment already exists.
  - **The idempotency key is `orderId`.** The window "the provider charged, but the commit did not happen" (the process crashed between the call and `SaveChanges`) leads to a repeated delivery and a second call. A real provider protects itself with an idempotency key, so `IPaymentProvider` takes `orderId` both for a charge and for a refund, and the fake remembers the outcome by key (in the replica's memory) and on a repeat returns the same outcome without charging a second time. The same key also makes the Polly retries after a timeout safe.
  - **Polly without a circuit breaker.** An attempt timeout of 5 s, up to 3 retries, exponential backoff with jitter, as for the phase 4 HTTP calls (docs/04). A breaker is not needed: the consumer processes messages one by one, and there is never a flood of calls to a provider that is down. And an open circuit would turn every next charge into an instant `payment.failed`, that is, into an order cancellation. Only transient errors and timeouts are retried; a decline (`Declined`) is a final answer, not an error.
  - **Refunds in the fake always succeed** in all modes. The phase has no "refund failed" scenario; if a real provider does not return the money after all retries, the handler throws an exception, and after retries the message goes to the DLQ, where it will be seen.
  - Refund concurrency: an `xmin` token on `payments`. Order publishes at most one `order.cancelled` per order, but a repeated delivery is possible, and the loser retries the message.
  - `payment-api` has **exactly 1 replica, no HPA**: the same lock-free outbox relay as in `order-api` and `inventory-api` (docs/04 "HPA"). "Exactly one" does not hold during a rolling update (`maxSurge: 1`): the old and the new pod work together for a while, an event may go out twice, and a message from `orders.order.v1` may reach the new pod after a rebalance while the old one is still charging. This is acceptable: the `id` of the outbox row is the `eventId`, consumers deduplicate, and a second charge is prevented by the idempotency key and the unique `order_id` (a code-review remark of step 6; the same is true for Order and Inventory).
  - The amount in `order.confirmed` is checked more strictly than the schema: at most 16 digits before the point, otherwise `numeric(18,2)` would not accept it **after** the charge, and a charge without a record would remain (security review of step 6). Such an event is a publisher error: the DLQ, and the deadline cancels the order.
  - The fake provider switch is protected only by configuration. If it is on, a `Warning` is written at startup. `overlays/azure` (phase 7) must not include the patch `payment-fake-provider.yaml` — this is written in the phase 7 prerequisites in the roadmap.
  - **The first start of a new consumer reads the topic from the beginning.** `AddKafkaConsumer` creates the group with `AutoOffsetReset=Earliest`, so that a new group does not miss events published before its first connection. When Payment was rolled out, the `payment-service` group read the whole history of `orders.order.v1`: two old orders from earlier steps were charged and refunded right away, because their `order.cancelled` (deadline) lies later in the same partition. The state converged thanks to the ordering by `orderId`, but with real money this would have been "charge for old orders and refund them". Rolling out a new consumer on a topic with history requires a decision on where it starts (`Latest` or the group's offsets set in advance).

## Timeouts

Two different timeouts — do not mix them up:

1. **The provider timeout** — inside Payment, Polly. It turns into an ordinary `payment.failed`.
2. **The saga deadline (FR-ORD-07)** — choreography has no coordinator that would notice that a reply never came (Inventory or Payment is down, a message got stuck in the DLQ). The owner of this timer is Order, as the owner of the order: a background service every `Order__Saga__SweepInterval` (15 s by default) moves orders in `Created`/`Confirmed` older than `Order__Saga__Timeout` (5 min by default) to `Cancelled` (`Timeout`) and publishes `order.cancelled`.
   - **The countdown starts at `CreatedAt`, that is, it is the deadline of the whole saga, not of each status** (a decision of step 5, a code-review remark): an order confirmed at 4:58 gets ~2 s for payment. This is deliberately simpler: one field, one index, and FR-ORD-07 is about an order that "does not hang" as a whole. If payment (step 6, Polly + the fake provider) starts to hit the remaining time regularly, `status_changed_at` is introduced and the countdown starts when the current status is entered.
   - A pass takes at most 100 orders; an order whose transition fails (for example, a conflict even after 3 attempts) is skipped and logged by `orderId`, the others in the batch are cancelled (both reviews of step 5). Values < 1 s are rejected at startup: a zero interval would bring the host down, a zero deadline would cancel all orders in progress.

## Races and why the state still converges

| Race | What happens | Result |
|------|--------------|--------|
| The deadline cancelled the order, and Inventory processed `order.created` later | Both events are in one partition of `orders.order.v1`: Inventory reserves first, then sees `order.cancelled` and releases the reservation. `reservation.created` reaches Order in the `Cancelled` status and is ignored | Reservation `Released` |
| The deadline cancelled a `Confirmed` order, but the payment had already gone through | Payment sees `order.confirmed` before `order.cancelled` in the partition: it charges first, then refunds. `payment.succeeded` is ignored in Order | Payment `Refunded` |
| The customer cancelled a `Created` order before the reservation | The same as the first row | Reservation `Released` |
| A repeated delivery of any event | The consumer is idempotent by `eventId`; Inventory also by `orderId` (one reservation per order), Payment by `orderId` (one payment per order) | No repeated effect |

The key condition: Inventory and Payment receive `order.cancelled` **after** the event they reacted to, because both events are in one partition (the `orderId` key). That is why the owners of the resource check the compensation themselves, not Order.

## Out of scope for the phase

- The UI for statuses and the cancel button in the SPA: the SPA has no basket and order pages yet (FR-WEB-01 partially), the E2E is at the API level, as in phase 3. Moved to phase 6.1 — [08-ui-for-manual-testing.md](08-ui-for-manual-testing.md).
- Partial reservation, waiting for goods to arrive, a repeated payment attempt.
- Storing card data: the fake provider does not accept it.

## Orchestration

The approach is [ADR-0022](adr/0022-saga-orchestration-approach.md): our own state machine in Order, commands through Kafka, replacing the choreography. The choreography at the moment of the replacement is the tag `saga-choreography` (commit `1ee6d55`); everything described above in this document is how it works, and it stays as material for the comparison. The external behaviour does not change: the HTTP API, the order statuses, the cancellation reasons and the final states from the scenario table are the same, and `web/e2e/saga.spec.ts` serves as a regression test.

### What changes compared to choreography

- **One coordinator.** The saga module in Order decides which step is next and sends **commands** to the participants. The participants no longer listen to `orders.order.v1` and know nothing about each other; each answers every command with an event.
- **Compensations are confirmed** (the owner's decision, step 9). Inventory answers `release-reservation` with `reservation.released`, Payment answers `refund-payment` with `payment.refunded`, in both cases with an `outcome`: `Released`/`NothingToRelease` and `Refunded`/`NothingToRefund`. The saga ends in the explicit state `Compensated`, and an unfinished compensation is visible.
- **The saga state is visible in one place:** `GET /api/v1/orders/{id}/saga` (only `admin`, the owner's decision, step 9). The E2E checks that the saga has finished with one request.
- **Order stops publishing `order.created`/`order.confirmed`/`order.cancelled`.** They have no consumers left (YAGNI, as in the "Topics and events" section). The `orders.order.v1` topic and its schemas are removed from the contracts; if an event is needed (notifications, phase 8), it comes back as a new fact.

### Commands and replies

The key of all messages is `orderId`; `correlationId` = `orderId`. A command's `causationId` is the `eventId` of the reply that caused the step; commands caused by an HTTP request or by the deadline have no causing message, and their `causationId` = `null` (just like `order.created`/`order.cancelled` now). A reply's `causationId` is the command's `eventId`.

| Topic | Sender | Message | `data` | Recipient → reply |
|-------|--------|---------|--------|-------------------|
| `inventory.commands.v1` | Order | `reserve-stock` | `orderId`, `items[productId, quantity]` | Inventory → `reservation.created` / `reservation.rejected` |
| `inventory.commands.v1` | Order | `release-reservation` | `orderId` | Inventory → `reservation.released` |
| `payments.commands.v1` | Order | `charge-payment` | `orderId`, `userId`, `totalAmount` | Payment → `payment.succeeded` / `payment.failed` |
| `payments.commands.v1` | Order | `refund-payment` | `orderId` | Payment → `payment.refunded` |
| `inventory.reservation.v1` | Inventory | `reservation.released` (new) | `orderId`, `outcome` (`Released` / `NothingToRelease`) | Order: the reservation compensation is finished |
| `payments.payment.v1` | Payment | `payment.refunded` (new) | `orderId`, `outcome` (`Refunded` / `NothingToRefund`), `paymentId` (only with `Refunded`) | Order: the payment compensation is finished |

- The replies to `reserve-stock` and `charge-payment` are the existing events; the contract does not change, except for the description of `causationId` (it is now a command).
- `NothingToRelease`/`NothingToRefund` is not an error: a compensation is sent when the outcome of the forward step is still unknown (see "Races"), and the participant answers that there was nothing to undo.
- The participants' logic moves as is: "all or nothing", locks, the amount check, Polly, the idempotency key. What changes is the input (a command instead of an Order event), and there is a reply to the compensation.
- **A repeated command with the same `eventId`** is cut off by `processed_messages` and publishes nothing: the reply to the first delivery is already in the outbox. The orchestrator does not send a repeat with a **new** `eventId` — each command leaves from exactly one saga transition.

### Saga state machine

The `order_sagas` table in the Order database: `order_id` (PK), `state`, `release_pending`, `refund_pending`, `created_at`, `updated_at`, an `xmin` token. The saga step, the order status transition, the commands in the outbox and `processed_messages` are **one transaction** (the same technique as `OrderTransitionRunner`).

| Saga state | Trigger | New state | Order | Commands |
|------------|---------|-----------|-------|----------|
| — | `POST /orders` | `Reserving` | `Created` | `reserve-stock` |
| `Reserving` | `reservation.created` | `Charging` | → `Confirmed` | `charge-payment` |
| `Reserving` | `reservation.rejected` | `Rejected` (end) | → `Cancelled (OutOfStock)` | — |
| `Charging` | `payment.succeeded` | `Paid` | → `Paid` | — |
| `Charging` | `payment.failed` | `Compensating` | → `Cancelled (PaymentFailed)` | `release-reservation` |
| `Reserving` | cancellation by the customer / deadline | `Compensating` | → `Cancelled (CustomerRequest / Timeout)` | `release-reservation` |
| `Charging` | cancellation by the customer / deadline | `Compensating` | → `Cancelled (CustomerRequest / Timeout)` | `release-reservation`, `refund-payment` |
| `Paid` | cancellation by the customer | `Compensating` | → `Cancelled (CustomerRequest)` | `release-reservation`, `refund-payment` |
| `Compensating`, `Compensated` without an expected refund | `payment.succeeded` | `Compensating` | stays `Cancelled` | `refund-payment` (again) |
| `Paid` | `POST /orders/{id}/complete` | `Completed` (end) | → `Completed` | — |
| `Compensating` | `reservation.released` / `payment.refunded` | `Compensated` (end) when both flags are cleared | — | — |

- `release_pending`/`refund_pending` are set together with sending the corresponding command and are cleared by the reply. A reply to a compensation that was not expected is ignored.
- **A reply in the wrong state is ignored** with a log entry, as in the choreography: for example, `reservation.created` in `Compensating` — `release-reservation` already lies in the topic right after `reserve-stock` and will release the reservation.
- After `payment.failed` no refund is needed: Payment guarantees that nothing is charged on a decline (the fake provider simplification above still applies).
- The order statuses and the HTTP rules (`409`, a repeated cancellation is `200` without new commands) do not change; whether a transition is allowed is still decided by the order's domain model, and the saga decides which commands to send.
- `Paid` is not the end of the saga: the order can still be cancelled by the customer (FR-ORD-06) with a refund. The final states: `Completed`, `Rejected`, `Compensated`.

### Timeouts

- **The saga deadline (FR-ORD-07)** moves to the orchestrator without changing the rules: sagas in `Reserving`/`Charging` older than `Order__Saga__Timeout` from `created_at` are cancelled (`Timeout`) with compensation. There are no separate timeouts for each step — the same argument as in step 5 (one field, one index); it is revisited if payment starts to hit the remaining time.
- **An unfinished compensation** is not repeated automatically: there is nothing to "undo the undo" with, and the command is not lost — it is in the topic or in the DLQ. The deadline pass finds sagas in `Compensating` for longer than the same period from `updated_at` and writes a `Warning` for each (`orderId`, which flags are not cleared) — **once per process**: repeating it on every pass (every 15 s, up to 100 sagas) would flood the log (security review of step 10). They are also visible in `GET /orders/{id}/saga`. We do not add metrics while there is no alerting (phase 7).

### Races

| Race | What happens | Result |
|------|--------------|--------|
| A cancellation (by the customer or the deadline) in `Reserving`, the reservation is not made yet | `release-reservation` goes into `inventory.commands.v1` **after** the `reserve-stock` of the same order (one partition). Inventory reserves (or refuses) first, then releases. `reservation.created`/`rejected` in `Compensating` is ignored | `reservation.released` (`Released` or `NothingToRelease`) → `Compensated` |
| A cancellation in `Charging`, the charge is still in progress (Polly up to ~35 s) | `refund-payment` goes into `payments.commands.v1` after `charge-payment`; Payment processes an order's commands in order | `payment.refunded` (`Refunded` if the charge went through, otherwise `NothingToRefund`) → `Compensated` |
| The charge and the refund overlapped: `refund-payment` answered `NothingToRefund`, and `charge-payment` succeeded later | Impossible in normal operation — Payment processes an order's commands in order. Possible while two `payment-api` pods work during a rolling update (a rebalance gave the refund to the new pod while the old one is still charging). `payment.succeeded` arrives when a refund is no longer expected | The orchestrator sends `refund-payment` again → `Refunded` (security review of step 11) |
| An HTTP cancellation and a participant's reply at the same time | Both change the `orders` and `order_sagas` rows; the loser on `xmin` re-reads and checks the state again (up to 3 attempts) | One of the two, without lost commands |
| A repeated command or reply | The recipient deduplicates by `eventId`, the participants also by `orderId`; the orchestrator ignores a reply it does not expect | No repeated effect |

The condition is the same as in the choreography: a compensation reaches the participant **after** the forward command, because both are in one command topic with the `orderId` key. The difference is in who owns the picture: now the orchestrator knows when the rollback is finished, not only that it was requested.

### Transition from choreography

- An Order migration creates `order_sagas` rows for unfinished orders: `Created` → `Reserving`, `Confirmed` → `Charging`, `Paid` → `Paid` (flags `false`). `Cancelled`/`Completed` need no rows: there are no transitions from these statuses; `GET /orders/{id}/saga` for them is `404`.
- The new participants do not read `orders.order.v1`. An order whose `order.created`/`order.confirmed` the old participant did not manage to process gets no reply and will be cancelled by the deadline with a compensation that will be answered with `NothingTo…`. The state converges at the cost of cancelling the orders that were in progress at the moment of the rollout; acceptable for a learning environment.
- The command topics are new, so `AutoOffsetReset=Earliest` for the new groups does not re-read any history (the step 6 lesson does not apply here). The rollout order of the services does not matter: the commands wait in the topic until the participant comes up.

### Implementation (step 10, PR-0087)

- **Domain:** `OrderSaga` is a separate aggregate next to `CustomerOrder` (linked only by `order_id` + an FK). A step returns a `SagaStep` (whether the saga moved and which `SagaCommand`s to send); Kafka and envelopes are unknown to the domain.
- **Who decides.** A participant's reply is led by the saga: it decides whether the reply fits the state (a late one is `Ignored`), and the order follows it. An HTTP cancellation/completion and the deadline are led by the order: its rules define `200`/`409`, and the saga follows. A mismatch between the order and the saga is not a race but a bug: an exception, the message goes to retries and the DLQ, and is not applied halfway (`SagaSteps`).
- **One transaction:** `OrderTransitionRunner` reads the order (with a tracker reset) and the saga, applies the step and with one `SaveChanges` writes both rows, the commands in the outbox and `processed_messages`. `xmin` on **both** rows: the confirmations of compensations change only `order_sagas`, and without its own token the second of two simultaneous confirmations would decide on a stale flag — the saga would stay in `Compensating` forever (the integration test "two confirmations at the same time").
- A command's `causationId` = the `eventId` of the reply that caused the step, or `null` for HTTP and the deadline; `OrderEvents` is removed, Order publishes only commands (`OrderMessageTopics`).
- The migration `AddOrderSagas`: the table, the index `(state, created_at)` for the deadline (the index `orders (status, created_at)` is removed — the deadline no longer uses it), a backfill of unfinished orders (checked by a test: roll the schema back to the previous migration → orders in all statuses → the migration → saga rows only for `Created`/`Confirmed`/`Paid`). The generated `xmin` column was removed by hand, as in step 5.
- `GET /api/v1/orders/{id}/saga` — only `admin`; `404` both for an unknown order and for an order without a saga.
- Between steps 10 and 11 the end-to-end flow did not work (Order already sent commands, the participants still listened to `orders.order.v1`); closed by step 11.

### Implementation (step 11, PR-0088)

- **Inventory** listens to `inventory.commands.v1`: `reserve-stock` and `release-reservation` (the handlers and parsers are renamed from `OrderCreated…`/`OrderCancelled…`; the reservation logic, the locks and the checks did not change). It answers every `release-reservation` with `reservation.released` (`Released`/`NothingToRelease`) in the same transaction as the release of the reservation; a repeat of the same command (the same `eventId`) does not answer a second time — the first reply is already in the outbox.
- **Payment** listens to `payments.commands.v1`: `charge-payment` and `refund-payment`; it answers every `refund-payment` with `payment.refunded` (`Refunded` with `paymentId` / `NothingToRefund`) in one `SaveChanges` with the payment record.
- A repeated `charge-payment` for an order that already has a payment gets no reply (only a log entry): the orchestrator sends `charge-payment` exactly once per saga and never resends it; if a reply were lost some other way, the deadline closes the saga (security review of step 11, LOW).
- **Found by a live run:** the shared `EventEnvelope.ReadEventType` (BuildingBlocks) checked `eventType` only against the event rule (`<aggregate>.<action>`) and rejected `reserve-stock` — every command went to retries and the DLQ. The handlers' unit tests call them directly, bypassing `KafkaConsumerService`, so they did not see it. The check now also accepts the command rule from docs/06 (words joined by single hyphens); the limits against log injection are kept. Two orders created before the fix were cancelled by the deadline, and their `release-reservation` went to the DLQ — they stayed in `Compensating`, and the deadline pass reported each of them exactly once: the "stuck compensation" scenario was checked live.
- A new consumer that subscribes to a topic that does not exist yet (the commands appear in Kafka on the first write, `auto.create.topics.enable`) gets `Unknown topic or partition` at startup and picks the topic up after a metadata refresh; live, this did not delay processing. *Corrected (PR-0103): the live run had a Kafka volume where the topics already existed. On an empty broker (CI) the delay is real: `order-service` subscribes to two topics, gets `inventory.reservation.v1` within seconds, but `payments.payment.v1` appears only with the first payment result and is assigned to the group only on the next metadata refresh (`topic.metadata.refresh.interval.ms`, 5 minutes by default). The order stays `Confirmed` with the charge already done. Since PR-0103 the subscribed topics are created at deployment, before the services start (docs/04 "Kafka topics").* In phase 7, where auto-creation will be off, the `.dlq` topics are created at deployment as well (roadmap).
- The choreography contracts are removed: `orders.order.v1` and the schemas `order.created`/`order.confirmed`/`order.cancelled` (the history is the tag `saga-choreography`). The sections above about the `order.*` events describe the choreography and are kept as material for the comparison.

### Out of scope for the step

- Metrics and alerts for stuck sagas — phase 7.
- A repeated payment attempt, a partial reservation — still out of the phase.

## Comparing choreography and orchestration

Both implementations passed the same scenarios (the `saga.spec.ts` E2E) on the same infrastructure: the same envelope, outbox, deduplication, DLQ, telemetry (ADR-0022, the selection criterion — only the coordination model changed). The choreography is the tag `saga-choreography` (steps 1–7, PR-0078…PR-0084), the orchestration is steps 8–11 (PR-0085…PR-0088).

### The facts

| Criterion | Choreography | Orchestration |
|-----------|--------------|---------------|
| Where the saga logic is | In three services: Order reacts to replies, Inventory to `order.created`/`order.cancelled`, Payment to `order.confirmed`/`order.cancelled`. The order of the steps is not written down as a whole anywhere | In one transition table (`OrderSaga` and three small types — ~200 lines of domain) inside Order |
| What the participants know | Order's events: Payment reads the amount from `order.confirmed`, Inventory the items from `order.created`; any change to Order's events affects everyone | Only their own commands and their own replies; nothing about each other or about the order as a process |
| What Order knows | Only its own statuses | All participants and the order of the steps — the central coupling moved into one place |
| Topics | 3 (`orders.order.v1` for everyone + 2 reply topics) | 4 (2 command topics, one per recipient + 2 reply topics) |
| Messages in the success scenario | 4 (`order.created`, `reservation.created`, `order.confirmed`, `payment.succeeded`) | 4 (`reserve-stock`, `reservation.created`, `charge-payment`, `payment.succeeded`) |
| Messages on cancellation after payment | 1 (`order.cancelled`, read by both participants) | 4 (2 compensation commands + 2 confirmations) |
| When the saga has finished | Nobody knows: Order knows that it requested the cancellation, but not whether the reservation was released and the money returned. The E2E polled Inventory and Payment separately | An explicit state `Compensated`/`Rejected`/`Completed`; one request `GET /orders/{id}/saga` |
| A stuck compensation | Not visible: there is no command, there is an event whose consumer "did not happen" | Visible: `Compensating` for longer than the deadline → one warning; checked live in step 11 |
| Code changes in the transition (without tests and migrations) | — | Order +700/−247 lines (2040 → 2493), Inventory +94/−71, Payment +66/−50 (mostly renames and one reply to a compensation each), BuildingBlocks +16/−7 |
| Bugs found along the way | The `order.created` parser did not read `eventType` — the very first new event in the topic would have taken the stock again (found during design, step 1); a new consumer re-read the whole history of the topic (step 6) | The type name check in the shared consumer let through only events — all commands went to the DLQ (found only by a live run, step 11); without `xmin` on `order_sagas`, two simultaneous confirmations left the saga in `Compensating` forever (step 10) |

### What the experiment showed

1. **The main difference is not in the code, but in who has the whole picture.** The number of messages in the success scenario is the same, the participants hardly changed. But in the choreography the "saga" exists only as a sum of reactions; there is nobody to ask "has it finished". This showed already in step 7: to check a cancellation, the E2E had to wait for two independent consumers. In the orchestration the same question is one field.
2. **A compensation with a confirmation costs more, but only it closes the saga.** The confirmations doubled the number of messages on cancellation and required a reply even to "nothing to undo" (step 9). In return, stuck compensations became an observable state, and there is protection against the "charge after refund" race (step 11): the orchestrator sees `payment.succeeded` when the refund is already confirmed and returns the money again. In the choreography the same race would go unnoticed — Order would ignore the late event.
3. **The ordering property had to be carried over explicitly.** The choreography was correct because `order.cancelled` lies in the same partition as the event the participant reacted to. In the orchestration this is kept by the docs/06 rule: a compensating command goes to the same topic and with the same key as the forward one. It would not have appeared by itself.
4. **The coupling did not disappear, it moved.** In the choreography each participant depends on the format of Order's events. In the orchestration the participants are independent, but Order knows all of them and their commands; adding a step (for example, delivery) is a change to one transition table, but also a single point that every change of the process goes through.
5. **The orchestration needed more state and more concurrency.** A second row with a version token, a migration that moves the orders "in flight", the rule "who leads the step" (a reply is led by the saga, HTTP by the order). The bugs of steps 10 and 11 are exactly in these places, not in the business logic.

### When to choose which (conclusion for the project)

- **Choreography** — when there are few steps, the order is obvious, the compensations are idempotent and "requested means it will be done" is enough; each service reacts to facts, and new consumers are added without changing the publisher (notifications in phase 8 are such a case: they need a fact, not a command).
- **Orchestration** — when you need to know that the process has finished (the money was returned, the reservation released), when there are timeouts and compensations that need confirmation, and when the process will change — a change to one transition table instead of a coordinated change to several services.
- For the MicroMart order saga, orchestration stays in `main`: a process with money, compensations and a deadline gains more from an explicit state than it loses from the central coupling. The choreography stays in the tag `saga-choreography` as a working example.
