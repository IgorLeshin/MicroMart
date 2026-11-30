# ADR-0022: Order saga orchestration — the engine, the command transport, where the orchestrator lives

- Status: Accepted (2026-10-02)
- Date: 2026-10-02
- Related: ADR-0010 (choreography first, then orchestration), ADR-0016 (Confluent.Kafka + our own wrapper; revisit the choice for orchestration in phase 6), NFR-ARC-03/04, FR-ORD-02/05/06/07, FR-INV-02/03, FR-PAY-01/02, [docs/07](../07-order-saga.md)
- Translated to English: 2026-11-29 (ADR-0023)

## Context

The choreography is ready and checked by E2E (steps 1–7, PR-0078…PR-0084). ADR-0010 requires rewriting the saga as orchestration and comparing the approaches in writing. We need to decide:

1. **The engine:** our own state machine on top of `BuildingBlocks.Messaging` or Wolverine (ADR-0016 left the choice exactly between these two; MassTransit is excluded by its licence).
2. **The transport of the orchestrator's commands** to the participants: Kafka or HTTP.
3. **Where the orchestrator lives:** inside Order or as a separate service.
4. **The fate of the choreography:** replace it, or keep both implementations side by side.

What already exists and what the decision relies on:

- `BuildingBlocks.Messaging`: a transactional outbox, a relay, a consumer that dispatches by `eventType`, deduplication by `eventId` (`processed_messages`), retries with backoff and a DLQ. The event envelope and the rules are in `docs/06`.
- Order already has the order state machine, `OrderTransitionRunner` (transition + outbox + deduplication in one transaction, `xmin`) and the saga deadline (FR-ORD-07).
- The participants (Inventory, Payment) are idempotent and check their own compensations (releasing a non-existent reservation is a no-op; a refund only after a charge).

Checked 2026-10-02: Wolverine is actively developed (6.x packages), it has a Kafka transport, an outbox on EF Core + PostgreSQL and sagas stored through EF Core.

## Options

### 1. The engine

**1a. Our own state machine (recommended).** The orchestrator is an explicit transition table "saga state × participant reply → new state + command", stored in PostgreSQL, with commands sent through the existing outbox.
- Pros: nothing new in the infrastructure; both implementations share the same envelope, telemetry and DLQ — the comparison is fair (only the coordination model changes); all the logic is visible and tested as plain code; the learning goal is to understand what an orchestrator does.
- Cons: we write correlation, step timeouts and state storage ourselves — the things a library gives.

**1b. Wolverine.**
- Pros: ready-made `Saga`, correlation, delayed messages for timeouts, its own outbox; getting to know a real library.
- Cons: Wolverine has its own envelope and its own inbox/outbox tables. To talk to Inventory/Payment with our envelope (`docs/06`) we would need our own mapper, and Order would end up with two outboxes; otherwise Wolverine would have to be dragged into all services, that is, rewriting what already works. The comparison would become "our code against a framework", not "choreography against orchestration".

### 2. The command transport

**2a. Kafka (recommended).** New command topics keyed by `orderId`, for example `inventory.commands.v1` (`reserve-stock`, `release-reservation`) and `payments.commands.v1` (`charge-payment`, `refund-payment`). The participants' replies stay events in their topics (`reservation.*`, `payment.*`).
- Pros: the command leaves in the same transaction as the saga step (outbox) and is not lost on a crash; the existing deduplication, retries and DLQ work; if a participant is unavailable, the command waits in the topic.
- Cons: asynchrony (the reply is a separate message); we need a naming rule for commands in `docs/06` and schemas in `docs/api/`.

**2b. HTTP.**
- Pros: a synchronous reply, easier to trace by eye.
- Cons: temporal coupling (if Payment is unavailable, the orchestrator holds the retries itself); the outbox does not give atomicity of "step + call", so we would need our own resend mechanism; the payment provider answers in up to ~35 s (Polly) — a long HTTP call inside a step. In essence we would rebuild what the outbox already gives.

### 3. Where the orchestrator lives

**3a. Inside Order (recommended).** A separate module in Order.Application/Infrastructure, its own table `order_sagas` (not fields in `orders`); the saga deadline moves to the orchestrator.
- Pros: the order and the saga are in one database — the order status transition and the saga step are atomic without a distributed transaction; no new deployment, replicas or Kafka group are needed.
- Cons: Order combines two responsibilities; the boundary is drawn by a module and architecture tests, not by a process.

**3b. A separate `order-saga` service.**
- Pros: a clean "order / process" separation.
- Cons: the order status lives in another service's database — one more "command → event" pair between the orchestrator and Order; one more service in compose and in the cluster (resources, NFR-CST-01).

### 4. The fate of the choreography

**4a. Replace it (recommended).** Orchestration replaces choreography in `main`; the state of the choreography is preserved by the git tag `saga-choreography` (code, E2E, document). The participants stop reacting to `order.created`/`order.confirmed`/`order.cancelled` and listen to commands. Events that nobody consumes any more are removed according to the versioning rules of `docs/06`.
- Pros: one model in the code; `saga.spec.ts` does not change (the external behaviour is the same) and proves that the replacement is equivalent.
- Cons: for the comparison you have to look at the tag, not at code next to it.

**4b. Both implementations behind a switch.**
- Cons: each participant has two inputs for one action and a risk of a double reservation/charge if the switch is wrong; it serves the learning goal worse than a tag + a written comparison.

## Decision

**1a + 2a + 3a + 4a** (the project owner's choice, 2026-10-02): our own state machine on top of `BuildingBlocks.Messaging`; commands through Kafka (one command topic per recipient, sent through the outbox); the orchestrator is a module inside Order with the table `order_sagas`; orchestration replaces choreography, and the state of the choreography is preserved by the tag `saga-choreography` on commit `1ee6d55` (PR-0084).

The deciding factors: the comparison of the approaches must differ only in the coordination model, not in the infrastructure; the existing outbox already gives atomicity of "saga step + command"; the order and the saga in one database need no distributed transaction.

## Consequences

- `docs/06`: a rule for commands — the name is in the imperative form (`reserve-stock`), one command topic per recipient, a command has exactly one consumer; the envelope is the same, `causationId` = the event that caused the step.
- `docs/api/`: JSON Schemas of the commands and AsyncAPI for the new topics — before code; removal of the unused `order.*` events — after the participants are switched over.
- `docs/07`, section "Orchestration": the saga state machine, the "reply → command" table, compensations, step timeouts, races (cancellation by the customer during a step).
- The external behaviour (HTTP API, the final states of the docs/07 scenarios) does not change — the step 7 E2E serves as a regression test.
- The ban on HPA for `order-api` stays (one outbox relay; backlog).
