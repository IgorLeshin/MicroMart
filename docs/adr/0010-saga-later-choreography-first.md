# ADR-0010: The saga is a later phase; choreography first, then orchestration

- Status: Accepted
- Date: 2026-09-21
- Related: FR-INV-02/03, FR-PAY-01/02
- Translated to English: 2026-11-29 (ADR-0023)

## Context

A saga needs working events, idempotency, observability and several services. Without them it turns into debugging blind.

## Decision

The saga is introduced in phase 6, after Kafka/outbox (phase 3), observability (phase 4) and Kubernetes (phase 5). First we implement **choreography** (events and compensations), then rewrite it as **orchestration** and compare the approaches in writing.

## Consequences

Before phase 6 an order has a simplified life cycle without distributed consistency. This known limitation is accepted deliberately.
