# ADR-0016: The client library for Kafka and the saga

- Status: Accepted (2026-09-26)
- Date: 2026-09-21
- Related: ADR-0007, ADR-0010, Q6
- Translated to English: 2026-11-29 (ADR-0023)

## Context

We need a .NET library for publishing and consuming events, the outbox, retries, and later for the saga. MassTransit v9 became commercial (v8 is open, but security patches are promised only "until 2026"); the free tier of v9 is conditional (on the organisation's revenue), and the terms must be read in the current licence.

## Options

1. **Confluent.Kafka directly** plus a small wrapper of our own (outbox relay, a consumer with idempotency, retry/DLQ). The most understanding of Kafka, the least magic.
2. **Wolverine** (open source, has a Kafka transport, an outbox and sagas): a lot is ready-made; we need to check how mature the Kafka integration is and whether it fits our conventions.
3. **Rebus** or **CAP**: lighter alternatives, with different Kafka support.
4. **MassTransit v9:** depends on the licence; v8 is acceptable only as a temporary option.

## Decision

- Phases 3–5: **Confluent.Kafka + a thin wrapper of our own**, hidden behind a port (a publisher and handler interface). This is the best way to understand the outbox, idempotency, retries and DLQ, rather than "plug in a package".
- Phase 6 (saga orchestration): come back to the decision with experience behind us; candidates: our own state machine on top of Kafka, Wolverine. We do not choose MassTransit.

## Consequences

In phase 3 we will have to write more infrastructure code ourselves (and cover it with tests); in return we understand every step. The port isolates the domain from the library, so replacing it is possible without rewriting the services.

## Clarification (2026-09-26)

The current MassTransit v9 licence was checked before the decision: since v9 (GA Q1 2026) the library is source-available/commercial (a licence key, $400–1200/month depending on the size of the organisation; the terms for organisations with revenue under $1M are vague — we cannot rely on them). v8 stays Apache 2.0 with security patches at least until the end of 2026, but taking into a new learning project a library whose latest major version has just become paid is not justified. This confirms the choice of Confluent.Kafka made above and removes the last reason to keep this ADR in the Proposed status.
